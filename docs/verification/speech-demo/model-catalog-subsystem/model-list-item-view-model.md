### ModelListItemViewModel Verification

#### Verification Approach

`ModelListItemViewModel` is verified through deterministic unit tests that construct rows directly
from library `SpeechModelDescriptor` values and assert the derived captions and flags. The row
touches neither the library catalog nor Avalonia, so no hardware, network or installed model is
needed.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Isolation**: Every test builds its own row; no shared state exists between tests

#### Acceptance Criteria

The unit passes when: a missing descriptor is rejected; identity, state and the update-available flag come from the
descriptor unchanged; each state maps to its documented caption; only not-downloaded, failed
and installed-with-an-update rows offer a download; the downloading and failure flags reflect the row; and a state
or update-flag change re-announces every derived value.

#### Test Scenarios

##### ModelListItemViewModel_Constructor_NullDescriptor_ThrowsArgumentNullException

**Scenario**: A row is built with no descriptor.

**Expected**: `ArgumentNullException`, rather than an unidentified model in the list.

##### ModelListItemViewModel_Constructor_Descriptor_CarriesDescriptorIdentityAndState

**Scenario**: A row is built from a descriptor.

**Expected**: Identity, display name, role and state all come from the descriptor unchanged.

##### ModelListItemViewModel_StatusText_EachState_ReturnsReadableCaption

**Scenario**: Each install state is presented.

**Expected**: Each maps to its documented human-readable caption.

##### ModelListItemViewModel_CanDownload_EachState_ReflectsRetryPolicy

**Scenario**: Each install state is presented.

**Expected**: Only not-downloaded and failed offer a download, so installed content is protected
and a retry after failure stays possible.

##### ModelListItemViewModel_UpToDateInstalled_CannotDownload

**Scenario**: A row is built for an installed model with no update available.

**Expected**: It reads `Installed`, reports no update and offers no download.

##### ModelListItemViewModel_UpdateAvailable_StatusTextAndCanDownload

**Scenario**: A row is built for an installed model whose descriptor has an update available.

**Expected**: The state is still `Downloaded`, the caption reads `Installed (update available)` and a download
(the update) is offered.

##### ModelListItemViewModel_ActionText_UpdateVersusDownload

**Scenario**: A missing row and an installed row with an update available are compared, and the latter then enters
the downloading state.

**Expected**: The button caption is `Download` for the missing row and `Update` for the out-of-date one; while the
update runs the caption reads `Updating` and no further download is offered.

##### ModelListItemViewModel_Constructor_UnavailableDescriptor_ShowsReasonAndOffersNoDownload

**Scenario**: A row is built from a descriptor that carries an unavailable reason, beside a plain
`FailedOrCorrupt` row. The catalog view model is then asked to download the unavailable row
(`ModelCatalogViewModel_DownloadAsync_UnavailableRow_DoesNotDownload`) while another model is listed.

**Expected**: The row reads `Unavailable`, carries the reason as `UnavailableReason` and in the failure message, and
offers no download, while the plain `FailedOrCorrupt` row still offers a retry; no download is started, the other row
is still listed and the unavailable row keeps its state.

##### ModelListItemViewModel_IsUpdateAvailable_Changed_NotifiesDerivedProperties

**Scenario**: An installed row's update-available flag is set.

**Expected**: The caption, download enablement and button caption are re-announced.

##### ModelListItemViewModel_IsDownloading_DownloadingState_ReturnsTrue

**Scenario**: A downloading row and an idle row are compared.

**Expected**: Only the downloading row reports an in-flight download.

##### ModelListItemViewModel_HasFailureMessage_ReflectsPresenceOfMessage

**Scenario**: A failure explanation is recorded on a row.

**Expected**: The row reports a failure message present only when there is one to show.

##### ModelListItemViewModel_State_Changed_NotifiesDerivedProperties

**Scenario**: A row's install state changes.

**Expected**: The caption, download enablement and progress visibility are all re-announced, so a
bound row cannot go stale mid-download.
