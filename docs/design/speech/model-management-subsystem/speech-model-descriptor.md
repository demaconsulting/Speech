### SpeechModelDescriptor

**Purpose**: Provide the immutable catalog read-model returned by
`SpeechModelCatalog.Enumerate()`, pairing one `ISpeechModel` with its install state at the
moment the snapshot was built.

**Data Model**: `Model` (`ISpeechModel`), `State` (`SpeechModelState`), `IsUpdateAvailable` (`bool`: the model is
installed - `Downloaded`, so loadable - but was installed from older pins than its download descriptor now declares;
always `false` for a descriptor built with the two-argument constructor), `UnavailableReason` (`string?`: why the
model's install state could not be read, for example a persistently locked active-bundle pointer; `null` normally and
for every constructor but the four-argument one; when set, `State` is `FailedOrCorrupt`), plus convenience passthrough
properties `Id`, `DisplayName`, `Role`, `LicenseName`, and `LicenseUrl` (`Uri?`, `null` when unknown) that delegate live
to the wrapped model's own properties (no caching). The type is a sealed record whose immutability is shallow: `Model`
is a reference to a model that is not itself copied, so the descriptor guarantees only that its own `Model`, `State` and
`IsUpdateAvailable` never change (its public properties have no setters). **Equality is defined** as: two descriptors
are equal when they wrap the same `Model` instance (reference identity, implemented explicitly so that a model type
overriding `Equals` cannot make distinct instances compare equal; `GetHashCode` uses the same identity) and have the
same `State`, `IsUpdateAvailable` and `UnavailableReason`; descriptors for different model instances are not equal even
if the models look alike, and descriptors for the same model with different states or update flags are not equal. Hosts
compare descriptors from successive `Enumerate()` calls to detect changes.

**Key Methods**:

- **SpeechModelDescriptor(model, state)**: Equivalent to the three-argument constructor with `false`; a separate
  overload (not an optional parameter) so already-compiled callers keep binding to it.
- **SpeechModelDescriptor(model, state, isUpdateAvailable)**: Validates `model` is not null and rejects
  `isUpdateAvailable == true` with a state other than `Downloaded` (only an installed model can have an update);
  otherwise a pure, immutable record construction.
- **SpeechModelDescriptor(model, state, isUpdateAvailable, unavailableReason)**: As above, and additionally rejects a
  blank `unavailableReason`, or one combined with the `Downloaded` state or an update flag (an unreadable install is
  neither loadable nor updatable). A separate overload so existing callers keep binding to the shorter ones.
- **Passthrough properties** (`Id`, `DisplayName`, `Role`, `LicenseName`, `LicenseUrl`): each reads the
  wrapped model's property on every access.
- **Equals(other) / GetHashCode()**: reference identity of `Model` plus `State`, `IsUpdateAvailable` and
  `UnavailableReason`.

**Error Handling**: Throws `ArgumentNullException` for a null `model` at construction and `ArgumentException` for an
update flag on a state other than `Downloaded` or an invalid unavailable reason; otherwise
never throws (it performs no I/O or store queries itself).

**Dependencies**: `ISpeechModel`, `SpeechModelState`.

**Callers**: `SpeechModelCatalog.Enumerate()`; hosts binding a model-settings-page UI list.
