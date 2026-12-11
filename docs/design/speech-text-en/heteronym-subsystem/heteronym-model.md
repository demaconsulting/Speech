### HeteronymModel

**Purpose**: Hold the trained model of the heteronym classifier as an immutable, thread-safe value and load it from a
strictly validated file. The unit owns the `HETW` file format (version 2), which is the exchange format between the
trainer and the runtime and is specified here byte for byte; the loader that never trusts a file; the writer that the
trainer and the tests use to produce files; and the lookups the classifier scores with. A model holds exact weights for
every headword group, a prior shared by the readings of a role, and the identity of the feature set, the inventory and
the concept catalog it was trained with. It knows nothing of words, tokens or features: it maps a reading id to its
group, and a 32-bit feature key to the integer weights of the readings of that group.

**Data Model**:

*Meaning of the numbers.* A **group** is the unit of training and of lookup: the lemmas of the inventory that share a
written form are one group (the form `wound` belongs to the lemmas `wind` and `wound`, so their readings are one
group), named by its smallest lemma. A group has one to 16 readings, each named by its reading id; a reading is in
exactly one group. For each group the model keeps the sorted 32-bit feature keys that carry a weight, and for each key
the weights of those readings of the group that have one. A weight is a signed 16-bit integer that is never 0 and never
-32768; a reading without a weight for a key scores nothing for it. A feature key that the group never saw in training
is not stored and has no weight. Nothing is hashed into a table that another word also writes to, so the weights of one
group depend only on that group's own rows (and the settings and the prior of the training), and retraining one word
changes the stored bytes of its group only. The **prior** is a weight for each pair of a reading role (the text after
the first dot of a reading id, such as `noun`) and a concept key (see *ConceptCatalog Design*): the grammar the concept
layer shares across the words that have a reading of the role. A real score is the integer score divided by the model's
`scale`; the model's `temperature`
calibrates the confidence (see *HeteronymClassifier Design*). Both are positive finite 32-bit floats, at most 1e6.

*Binding.* A model names readings by id and never by position, and is independent of any inventory: a classifier
resolves the ids it knows, a reading without a weight scores zero, and a reading the model does not name has no group
(`TryFindReading` is false) and gets no shared prior either. The identity of what the model was trained with is in
the header: the feature-set version, the inventory version, the concepts version and the SHA-256 of the concept tables.
The loader returns these values whatever they are; whether they fit the running build is decided by the classifier (see
*HeteronymClassifier Design*), so a well-formed model of another version is an incompatible model, not a damaged one.

*File layout* (little endian, a fixed 128-byte header followed by the stored payload):

| Offset | Size | Field | Rule |
| ---: | ---: | --- | --- |
| 0 | 4 | magic | the ASCII text `HETW`, checked first even in a short file |
| 4 | 2 | formatVersion | 2 |
| 6 | 2 | flags | bit 0 set: the payload is raw Deflate; any other bit is rejected |
| 8 | 2 | featureSetVersion | at least 1 (a version other than this build's loads; the classifier reports it) |
| 10 | 2 | inventoryVersion | at least 1 (the classifier checks it against the inventory) |
| 12 | 2 | conceptsVersion | at least 1 (the classifier checks it against the embedded catalog) |
| 14 | 2 | reserved | zero |
| 16 | 4 | temperature | float32, finite, greater than 0, at most 1e6 |
| 20 | 4 | scale | float32, finite, greater than 0, at most 1e6 |
| 24 | 4 | trainerVersion | informational; 0 when unknown |
| 28 | 4 | readingCount | the number of reading ids, at most 65,535 |
| 32 | 4 | groupCount | at most readingCount; zero exactly when readingCount is zero |
| 36 | 4 | priorCount | the number of prior weights |
| 40 | 4 | keyCount | the number of keys over all groups; zero when there is no group |
| 44 | 4 | weightCount | the number of weights over all groups; at least keyCount and at most 16 times keyCount |
| 48 | 4 | payloadLength | the inflated payload size in bytes, exact, at most 32 MiB |
| 52 | 4 | storedLength | the number of bytes after the header; the whole rest of the file |
| 56 | 4 | checksum | FNV-1a 32-bit hash of the **stored** bytes |
| 60 | 4 | reserved | zero |
| 64 | 32 | dataManifestSha256 | informational; all zero when unknown |
| 96 | 32 | conceptsSha256 | the SHA-256 of `concepts.tsv` followed by `lists.tsv` as the model was trained |

The header is not covered by the checksum; every field of it is validated on its own. The FNV-1a hash starts at
2,166,136,261 and for each byte takes the exclusive or with the byte and multiplies by 16,777,619, modulo 2^32.

*Payload* (before compression), six parts one after the other with nothing between them:

1. **String table**: `readingCount` reading ids in strictly ascending ordinal (code unit) order, each a varint length
   (3 to 64) and that many ASCII bytes that form a reading id (see *ReadingInventory Design*). The position in this
   table is the id's *ordinal*
2. **Prior**: a varint number of roles, then for each role in strictly ascending ordinal order a varint length (1 to
   62) and the ASCII bytes of the role, a varint number of entries (at least 1), the entry keys as ascending gaps and
   the entry weights as little-endian int16. A role is valid when `a.` plus the role is a reading id. The number of
   roles is at most `priorCount`, the entries over all roles are exactly `priorCount`
3. **Group table**: `groupCount` groups ordered by the ordinal of their first reading (strictly ascending): a varint
   number of readings (1 to 16), those readings' ordinals strictly ascending, and a varint number of keys. Together
   the groups name every ordinal of the string table exactly once, and their key counts add up to `keyCount`. The
   position of a reading within its group is its *position*
4. **Key column**: the keys of every group, group after group, each group's keys strictly ascending as gaps
5. **Mask column**: for every key in the same order, a varint reading mask: bit `j` says that the group's reading at
   position `j` has a weight for the key. A mask is never 0 and has no bit for a position the group does not have; the
   set bits add up to `weightCount`
6. **Weight column**: for every key in the same order, and for each set bit of its mask in ascending order, the weight
   as a little-endian int16 (never 0, never -32768)

*Gaps.* Strictly ascending 32-bit keys are stored as the first key itself and then, for each next key, the difference
to the previous key minus 1, each as an unsigned LEB128 varint. A key above 4,294,967,295 is a defect. A *varint* has
at most five bytes, its fifth byte is at most 0x0F, and where a count or an ordinal is read it must fit a positive
32-bit integer. The three columns are separate so that bytes of one kind lie together, which Deflate rewards (measured
at about 8 percent smaller than one group after the other). The payload length is exactly the length of its parts. When
the Deflate flag is clear the stored bytes are the payload and the two lengths are equal.

*In memory*: the reading ids and a dictionary from id to ordinal; per reading its group and position; per group the
ordinals of its readings and the span of its keys; the keys of all groups in one sorted array with each group's span;
per key the span of its weights, with the weights' positions (bytes) and values (int16) in parallel arrays; the role
names with the keys and weights of the prior. Counts, versions, temperature, scale, trainer version, the concepts hash
and the manifest hash are properties. A weight lookup is one probe sequence of a hash index (see below) and a scan of
the at most 16 entries of the row, without allocation.

*The hash index.* Besides the sorted keys, the loader derives, and keeps in memory only, an open-addressing hash index
over the keys of each group and over the prior keys of each role: for each range of keys a table of the smallest power
of two of at least twice its keys (and at least two) slots, each slot holding the position of a key or -1. The slot of a
key is its low bits (the keys are Murmur3-finalized hashes, so they spread evenly) and a collision moves to the next
slot, wrapping. A lookup reads slots until it finds the key or an empty slot, so the common lookup, a key the group has
no weight for, costs one or two reads instead of the eleven steps of a binary search over the largest group (2,041 keys
in the committed model). The index is not in the file, it adds about 0.8 MB and 0.4 ms to the load of the committed
model, and it cannot change a result: `FindKey` returns the position a binary search over the sorted keys of the group
would, and `GetPriorWeight` the weight of the prior key a binary search would find (a test compares the two for every
key of the committed model's groups and of a model with colliding keys, and the classifier's scores against a reference
scorer for every training and development row). The sorted key arrays stay the stored form and the public view
(`GroupKeys`, `PriorKeys`).

**Loading rules** (`Load(byte[])` and `Load(Stream)`; the checks run in this order and each failure is an
`InvalidDataException` with a fixed message that names the defect and never the data):

1. The stream form reads at most 32 MiB plus 1 MiB plus the header (the largest accepted file) and rejects more, so an
   endless stream is stopped. The stream is read to its end, neither disposed nor retained
2. **Magic**: a file that does not start with `HETW` (including an empty or two-byte file) is reported as not a model;
   a file with the magic but fewer than 128 bytes is reported as truncated
3. **Header fields**: the format version, the flags, the feature-set version, the inventory version, the concepts
   version, the reserved fields, the temperature and the scale are each checked against the table above
4. **Counts and lengths**, before any payload byte is read or any large buffer is allocated, in this order: the payload
   length against the cap of 32 MiB; the reading count against 65,535, the group count against the reading count (and
   zero exactly when the reading count is zero); the key count (zero without groups) and the weight count between the
   key count and 16 times it; the payload length against the least size the declared counts need,
   `5 * readingCount + 2 * groupCount + 1 + 2 * keyCount + 2 * weightCount + 3 * priorCount` (a reading id has a
   length byte, at least three characters and one byte in a group; a group has a reading count and a key count; the
   prior has its role count; a key has a gap and a mask; a weight has two bytes; a prior weight has a gap and two
   bytes); the stored length against the bytes actually present (fewer present is a truncated file, more present is
   trailing bytes); for an uncompressed payload the stored and the payload length must be equal; for a Deflate payload
   the payload length must not exceed what the stored length can inflate to (Deflate cannot exceed 1,032 bytes out per
   byte in, plus a small constant), which rejects a hostile declared size without inflating
5. **Checksum**: the FNV-1a hash of the stored bytes must equal the header's, and this is verified **before** anything
   is inflated, so no byte of a corrupted compressed region reaches the inflater
6. **Strict inflation** (below), for a Deflate payload, into a buffer of exactly the declared payload length
7. **Structure**, in the payload order, each part decoded strictly: the string table (each id of a valid length and
   syntax, strictly ascending, so unique); the prior (roles valid and strictly ascending, each with at least one entry,
   no more roles or entries than declared, keys ascending and within 32 bits, weights neither 0 nor -32768, exactly
   `priorCount` entries); the group table (a group of one to 16 readings, ordinals ascending and inside the table, no
   reading already in another group, first readings strictly ascending, no more readings or keys than declared, and
   at the end every reading named and the key total equal to the header's); the key column (ascending, within 32
   bits); the mask column (never 0, no bit beyond the group's readings, the running weight total never above the
   header's and at the end equal to it); the weight column (it must fit the rest of the payload, no weight 0 or
   -32768); and finally the position must be exactly the end of the payload

Because the arrays of the decoder are sized by header counts that the check against the payload length has bounded, and
the payload buffer is sized by the declared length that is capped, no allocation depends on an unchecked count of the
file.

*Strict inflation.* A `DeflateStream` cannot say whether a stream ended properly: a stream that is cut off can deliver
all its data and then report the end exactly as a complete one, and it reads its input in large chunks. The stored
region is therefore served through a private read-only `RegionStream` that withholds the last byte until every earlier
byte was read and a read still wants data. An inflater asks for more input only when it has consumed everything given
and still needs data, so a read beyond the region means the stream has no end inside it (cut off), and a last byte that
was never asked for means the stream ended earlier and the rest is trailing bytes. The inflater fills exactly the
declared length; it then must produce no further byte (otherwise the stream is longer than declared), must not have
been starved (otherwise it is cut off), and must have taken the whole region (otherwise trailing bytes remain). At most
the declared length plus one byte is ever inflated, so a hostile stream, such as an inflation bomb, can never produce
more than the capped, declared size. An exception of the inflater that is not already `InvalidDataException`
(`InvalidOperationException`, `ArgumentException`, `IOException`, `IndexOutOfRangeException` or
`NotSupportedException`) is wrapped in `InvalidDataException`, so the loader has one failure type.

*Writer.* The writer takes the header values and the groups (each with its reading ids and `(key, reading index,
weight)` triples in any order) and the prior (`(role, key, weight)` triples in any order) and produces the one canonical
file. It sorts the reading ids ordinally into the string table, orders the groups by the ordinal of their first
reading, and orders every group's reading ids, keys and the roles and prior keys ascending; a weight of zero is the same
as no weight, and a key whose weights are all zero is not stored. The three columns are written as above, the payload
compressed at the smallest Deflate size or raw, with the format version, the flag, the counts, the lengths, the
feature-set version of the running build (`HeteronymFeatureExtractor.FeatureSetVersion`) and the checksum computed. The
concepts version and hash default to those of the embedded catalog. Because the output is the canonical form, the same
model gives the same bytes whatever the order of the input.

**Key Methods**:

- **Load(image)** and **Load(stream)** (internal): the loader above. A null argument throws `ArgumentNullException`
- **TryFindReading(id, out group, out position)**: the group and the position within it of a reading id (exact,
  ordinal comparison); false, with -1 for both, when the model does not name the reading
- **ReadingIdAt(ordinal)**, **GroupReadingCount(group)**, **GroupReadingId(group, position)**, **GroupKeys(group)**:
  the string table, the readings of a group in position order and the sorted keys of a group, for the classifier, the
  trainer and the diagnostics
- **FindKey(group, key)**, **RowOrdinals(row)**, **RowWeights(row)**, **GetWeight(group, position, key)**: the row of a
  key within a group (-1 when the group has no weight for the key; one probe sequence of the hash index) with the
  positions and the integer weights of the
  readings that have one, and the weight of one reading, 0 for a key or a reading without one. Allocation-free and
  thread-safe
- **FindRole(role)**, **GetPriorWeight(role index, key)**, **RoleAt**, **PriorKeys**, **PriorWeights**: the index of a
  role (-1 when the prior has none) and the prior weight of a role for a concept key (through the hash index), 0 when
  there is none
- **HeteronymModelWriter.Compile(inventoryVersion, temperature, scale, groups, prior, compress, trainerVersion,
  dataManifestSha256, conceptsVersion, conceptsSha256)** (internal): builds the bytes of a model. It validates the
  header fields with the loader's limits and refuses everything the loader refuses (a group without readings or with
  more than 16, an ill-formed or repeated reading id, a reading in two groups, a weight for a reading the group does
  not have, a weight of -32768, the same `(key, reading)` or `(role, key)` twice even when one weight is zero, an
  ill-formed role, a hash that is not 32 bytes, more readings than 65,535 and a payload above the cap), so a model it
  produces always loads
- **HeteronymModelWriter.ToUncompressedImage(image)**: rewrites a valid file with the Deflate flag cleared and the
  checksum recomputed, every other field unchanged. The compressed and the raw form of one model give identical bytes,
  so a later staleness check can compare two models byte for byte without depending on the Deflate implementation of a
  runtime
- **ModelBinaryFormat** (internal, static): the header parser, the checksum, the varint reader and writer, the
  compressor and the strict inflater, used by the loader and the writer alike so the two cannot disagree

**Error Handling**: every defect of a file is an `InvalidDataException` with a fixed message that names the defect (for
example `The heteronym model file is corrupt: the checksum does not match.`) and never carries the data of the file.
Null arguments throw `ArgumentNullException`; the writer throws `ArgumentOutOfRangeException` or `ArgumentException`
for input the loader would refuse. The loader contains nothing else: whatever the bytes are, the result is a loaded
model or an `InvalidDataException`, which a seeded mutation test over valid files proves. A file of another format
version is rejected, never read on a guess; a file of another feature-set, inventory or concepts version loads and is
judged by the classifier. Floats are read as binary, never parsed from text, so the current culture has no effect.

**Dependencies**: the framework (`DeflateStream`, `BinaryPrimitives`, `BitOperations`); the FNV constants of
`FeatureHashing`; `ReadingIdSyntax` of the reading inventory (the grammar of a reading id and of a role); and, in the
writer only, `HeteronymFeatureExtractor.FeatureSetVersion` and the version and hash of `ConceptCatalog.Embedded` as the
defaults of a model it writes.

**Callers**: `HeteronymClassifier` (the weights, the prior and the identity), `HeteronymModelProvider` (loading), the
trainer (the writer and the loader, for the checks of a committed model) and the tests.
