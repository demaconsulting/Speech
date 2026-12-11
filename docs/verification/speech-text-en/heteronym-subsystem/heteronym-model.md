### HeteronymModel Verification

#### Verification Approach

`HeteronymModel`, `HeteronymModelWriter` and the `HETW` rules they share through `ModelBinaryFormat` are
verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Tests/HeteronymSubsystem/HeteronymModelTests.cs`. The files under test are
produced by the real writer from a standard model (four groups of one to three readings, one of them without weights,
eight keys at the extremes of the 32-bit range and in the middle, ten weights with the largest magnitudes, and a prior
of three weights for two roles), and the defect tests change one field or one region of such a file. The payload cases
build a payload byte by byte from a valid reference payload (two readings in one group, one key, one weight), change
one thing, and wrap it in a header whose counts and checksum are consistent, so a case fails for its defect and nothing
else. The hardest cases forge a file so that every cheap check passes: the stored length and the checksum are recomputed
after the tampering, so only the strict inflater and the structural decoding can reject it, and a Deflate stream is
built by hand for the inflation bomb and for the largest allowed payload of zeros. A seeded fuzz test applies thousands
of random mutations to valid files of both representations. No fake is needed.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK, on every target framework of the library
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Tests`
- **Isolation**: every test builds its own bytes; the fuzz test uses a fixed seed so a failure is reproducible; the
  culture test restores the current culture. The tests that build a 32 MiB payload of zeros need a few tens of
  megabytes of memory

#### Acceptance Criteria

- **Round trip**: a model round-trips with every header field, group, weight and prior weight preserved, compressed and
  raw; a model without groups or without weights is valid; loading from a stream equals loading from bytes; the culture
  has no effect; null arguments are rejected
- **Group lookup**: readings are found by id in canonical order, a weight comes only from the reading's own group, an
  absent key, reading or role gives zero or no result, a lookup allocates nothing, and the hash index of the lookups
  gives exactly the rows and prior weights of a binary search over the sorted keys
- **Identity**: a well-formed model of another feature-set, inventory or concepts version, or another concepts hash,
  loads with those values preserved
- **Strict format**: every defect of the header, the counts, the lengths, the checksum, the payload structure and the
  Deflate stream is rejected with a message that names it, even when the lengths and the checksum are forged to match
- **Bounds**: no file, however it lies about its sizes, makes the loader allocate more than a fixed cap
- **Only the documented exception**: arbitrary seeded mutations only load or throw `InvalidDataException`
- **Writer**: the same model gives the same bytes whatever the order of the input; the compressed and the raw form
  rewrite to identical bytes; input that the loader would refuse is refused by the writer

#### Test Scenarios

##### Round trip

**Tests**: `HeteronymModel_Load_RoundTrip_PreservesHeaderWeightsAndPrior`,
`HeteronymModel_Load_Stream_EqualsLoadBytes`, `HeteronymModel_Load_NoGroupsOrNoWeights_IsValid`,
`HeteronymModel_Load_NullArgument_ThrowsArgumentNullException`,
`HeteronymModel_Load_UnderArabicCulture_LoadsSameModel`

A compressed model with inventory version 2, temperature 1.5, scale 64, trainer version 77, concepts version 9 and
distinct manifest and concepts hashes loads with those values (the feature-set version is that of the running build, 2)
and with 8 readings, 4 groups, 8 keys, 10 weights, 3 prior weights and 2 roles. Every weight is read back, including
the keys 0, 1, 1,000, 0x80000000, 4,000,000,000 and `uint.MaxValue`, the weights -32,767 and 32,767 and the prior
weights 12, -34 and 5; the header bytes of the file show format version 2, the Deflate flag and the hashes at their
offsets. A stream gives the same model as its bytes and is not disposed. A model with no groups and a model whose group
has only zero weights load and score nothing. Null arguments throw. Under `ar-SA` a model loads with the same
temperature, weights and prior, because floats are binary and never parsed from text.

##### Group lookup

**Tests**: `HeteronymModel_TryFindReading_ReadingsAndGroups_AreInCanonicalOrder`,
`HeteronymModel_GetWeight_AbsentKeyOrReading_IsZero`,
`HeteronymModel_FindKeyAndGetWeight_AreAllocationFreeAndCompact`,
`HeteronymModel_FindKeyAndGetPriorWeight_EqualBinarySearchOverTheSortedKeys`,
`HeteronymClassifier_ScoreModel_TrainAndDevRows_EqualsTheReferenceScorer` (in the trainer's test project, which owns the
data)

The eight ids come back in ascending order; `record.verb` is the second reading of the third group; the group of
`wound.injury` has three readings; an id the model does not name (`record.adj`) has no group and gives -1 for both
results; the keys of a group are ascending and an empty group has none. A key nobody has, a key of another group, a key
only the other reading of the group has and a key of another group all give
zero, a present key lists only the readings that have a weight, in ascending position order. A model of 20 groups with
3,000 keys each (120,000 weights) answers 6,000 lookups with no allocated byte, and its file is no larger than six
bytes per weight.

The hash index is compared with a binary search over the sorted keys: a model of four groups (300 keys that all share
their low 12 bits and the ends of the key range, 2,000 consecutive keys, one key and none) and a prior of two roles is
probed with every key, its neighbors (the key plus and minus one, with the low bit and a high bit flipped), 3,000 seeded
pseudo-random keys and the ends of the range, more than 20,000 probes in all, and `FindKey` and `GetPriorWeight` must
give the row or weight of the binary search every time (an empty group gives -1). The classifier's scores are compared,
in the trainer's tests, with a reference scorer that implements the plain definition (a binary search of the group's
sorted keys for every feature, a scan of the row for the reading, a binary search of the role's prior keys for every
concept) for every candidate of every aligned ambiguous training and development row of the committed data with the
committed model (more than 20,000 rows, no holdout or generalization row): not one score differs, and the choice and the
explanation of the classifier, whose terms add up exactly, agree with the scores.

##### Identity and the shared prior

**Test**: `HeteronymModel_Load_OtherVersionsOrConceptsHash_LoadAndArePreserved`; the prior is checked in the round trip

A well-formed file whose feature-set version is 7, inventory version 40,000, concepts version 5 and whose first
concepts hash byte differs loads with every one of those values and its weights, so the caller can report it as
incompatible rather than invalid. The prior gives 12 and -34 for the concepts 0 and `uint.MaxValue` of the role `noun`,
5 for a concept of the role `verb`, 0 for a concept the role has no weight for and no role for `adj`.

##### Header and lengths

**Tests**: `HeteronymModel_Load_WrongMagic_IsRejectedAsForeignFile`,
`HeteronymModel_Load_ShortHeader_IsRejectedAsTruncated`, `HeteronymModel_Load_OtherFormatVersion_IsRejected`,
`HeteronymModel_Load_InvalidHeaderField_IsRejected`, `HeteronymModel_Load_InvalidTemperatureOrScale_IsRejected`,
`HeteronymModel_Load_BoundaryTemperatureAndScale_AreAccepted`, `HeteronymModel_Load_ImpossibleCounts_AreRejected`,
`HeteronymModel_Load_PayloadLengthNotFittingCounts_IsRejected`, `HeteronymModel_Load_StoredLengthMismatch_IsRejected`

A file that does not start with `HETW` is reported as not a model, even when it is two bytes long; a file with the
magic and fewer than 128 bytes is reported as truncated. Format versions 1 and 3 are rejected with a message that names
the version. The field theory rejects an unknown flag bit, feature-set, inventory and concepts version 0 and a non-zero
reserved word at either place, each with a message that names the field. A temperature or scale that is NaN, zero,
negative or above 1e6 is rejected, and 1e6 and a tiny positive value are accepted. A reading count of 65,536, more
groups than readings, zero groups for 8 readings, fewer weights than keys, more than 16 weights per key and more keys
than weights are rejected as counts that cannot be true, and a payload length of 20 bytes for the
declared counts is rejected as too small. A stored length shorter than the bytes present reports trailing bytes, a
longer one reports truncation, and an uncompressed payload whose stored and payload lengths differ is rejected.

##### Checksum and Deflate integrity

**Tests**: `HeteronymModel_Load_ChangedStoredByte_FailsChecksum`,
`HeteronymModel_Load_CutOffDeflateWithForgedLengthAndChecksum_IsRejected`,
`HeteronymModel_Load_TrailingBytesInsideDeflateRegion_IsRejected`

Changing one stored byte, or the checksum field, in both representations fails with the checksum message, which is
raised before anything is inflated. A Deflate stream with its last 1 or 5 bytes removed is rejected as cut off although
the stored length and the checksum were recomputed to match (the case a plain Deflate reader accepts). Bytes after the
end of the Deflate stream inside the stored region are rejected as trailing, and a declared payload one byte longer or
shorter than the stream holds is rejected.

##### Payload structure

**Tests**: `HeteronymModel_Load_ReferencePayload_Loads`, `HeteronymModel_Load_MalformedPayload_IsRejected`,
`HeteronymModel_Load_BadVarints_AreRejected`

The reference payload loads. Each of 30 malformed payloads (the reference with one defect and a consistent header) is
rejected with the message that names the defect: reading ids that are out of order, repeated, in uppercase, of two
characters or longer than the payload; a group without readings, with readings out of order or outside the table, with
17 readings, or with more readings than the table; a reading in two groups, groups out of order, a reading in no group;
more or fewer keys than declared; a mask of zero or one that names a reading the group does not have; more weights than
declared; a weight of 0 or -32,768; a key above the 32-bit range; a trailing byte; and for the prior a role that is
ill-formed, out of order, without entries or in excess of the prior weights, a prior weight of 0 or -32,768, a prior key
above the range and fewer prior weights than declared. A varint longer than five bytes, with bits above 32 or cut off is
rejected.

##### Allocation bounds

**Tests**: `HeteronymModel_Load_EndlessStream_IsRejected`, `HeteronymModel_Load_PayloadLengthAboveCap_IsRejected`,
`HeteronymModel_Load_CountsLargerThanThePayload_AreRejectedWithoutAllocatingForThem`,
`HeteronymModel_Load_InflationBomb_IsRejected`, `HeteronymModel_Load_LargestAllowedPayloadOfZeros_IsRejectedAsBadData`

A stream that never ends is rejected as larger than the largest accepted file after reading only that much. A payload
length above 32 MiB is rejected before any inflation. A header that claims 65,535 readings, a million keys and half a
million prior weights over a payload of a few hundred bytes is rejected with less than 256 KiB allocated. A declared
payload that the stored bytes could not inflate to even at the maximum ratio is rejected without inflating, and a stream
of 64 MiB of zeros under a header that declares 300,000 bytes is rejected as longer than declared. A valid stream of
32 MiB of zeros at the largest allowed size is inflated and then rejected as a payload that is not a model.

##### Seeded fuzz

**Test**: `HeteronymModel_Load_SeededFuzz_OnlyLoadsOrThrowsInvalidDataException`

Six thousand mutations of four valid files (two models, each compressed and raw) by a deterministic generator (byte
flips, truncation, extension and changes of header fields, with and without a repaired checksum) each either load or
throw `InvalidDataException` and nothing else; more than half are rejected.

##### Writer

**Tests**: `HeteronymModelWriter_Compile_InputOrderAndZeroWeights_DoNotChangeBytes`,
`HeteronymModelWriter_ToUncompressedImage_CompressedAndRaw_AreIdentical`,
`HeteronymModelWriter_Compile_InvalidInput_Throws`

The standard model given in the reverse order of its groups, of the readings of each group (with the weights renumbered)
and of its weights and prior weights, with a weight of zero and a prior weight of zero added, gives the same bytes as
the standard order. The compressed and the raw form of one model rewrite to byte-identical uncompressed images, and the
compressed file differs in length from the raw one. The writer throws `ArgumentNullException` for a null input, and for
the header fields (inventory versions 0 and 65,536, a NaN, zero or negative temperature or scale, a concepts version 0,
manifest and concepts hashes of 31 and 33 bytes), `ArgumentException` for a group with no or 17 readings, an uppercase
or repeated reading id, a reading in two groups, a key given twice for one reading (also with a zero weight), a weight
of -32,768, an ill-formed or repeated prior role-key pair and a prior weight of -32,768, and
`ArgumentOutOfRangeException` for a weight that names a reading the group does not have.
