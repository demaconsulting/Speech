### CleanCommand Verification

#### Verification Approach

The command is verified with a `FakeCliModelCatalog` that tracks `CleanUpLeftovers` calls, with a
capturing `Context` and a controlled `CancellationToken`. One out-of-process test in
`test/DemaConsulting.Speech.Cli.Tests/IntegrationTests.cs` (outside this subsystem's review set) proves
the nothing-to-clean-up path against the built tool.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- `FakeCliModelCatalog`; no network

#### Acceptance Criteria

The command is verified when cleanup is reported successful whether or not anything was cleaned, `--previous`
reaches the catalog (and only then), a cancellation is reported with a non-zero exit code, and invalid arguments are an
`ArgumentException`.

#### Test Scenarios

##### CleanCommand_Run_KnownModel_CleansUpAndReportsSuccess

**Scenario**: A known model is cleaned.

**Expected**: The catalog's cleanup is called and success is reported.

##### SpeechCli_CleanCommand_Invoked_NothingToCleanUp_ExitsCleanly

**Scenario**: The built tool is run for a model with nothing to clean up.

**Expected**: The exit code is `0`.

##### CleanCommand_Run_RealStoreWithPartialArtifact_RemovesArtifactAndSucceeds

**Scenario**: A real store holds an interrupted-operation staging directory and a stale replaced directory for
a model, and `clean` runs through the production adapter.

**Expected**: Both artifacts are removed and the exit code is zero.

##### CleanCommand_Run_CanceledDuringCleanup_ReportsErrorExitCode

**Scenario**: The catalog's cleanup blocks until the token is canceled while it is running.

**Expected**: The cancellation is reported, the exit code is non-zero and no exception escapes.

##### CleanCommand_Run_Canceled_ReportsErrorExitCode

**Scenario**: The token is canceled before the cleanup starts.

**Expected**: An error is reported with exit code `1` and no exception escapes.

##### CleanCommand_Run_WithoutPreviousFlag_KeepsPreviousBundle

**Scenario**: `clean <modelId>` without `--previous`.

**Expected**: The catalog's cleanup is called with `includePrevious = false`.

##### CleanCommand_Run_PreviousFlag_RemovesPreviousBundleAndSaysSo

**Scenario**: `clean <modelId> --previous` and `clean --previous <modelId>`.

**Expected**: The catalog's cleanup is called once with `includePrevious = true`, the output mentions the previous
bundle and the exit code is zero.

##### CleanCommand_Run_RealStoreWithBundles_PreviousFlagRemovesPreviousNeverActive

**Scenario**: A real store holds an active bundle, a previous bundle and an unused bundle (hand-written layout and
pointer), and `clean` and then `clean --previous` run through the production adapter.

**Expected**: The plain `clean` removes only the unused bundle; `clean --previous` removes the previous bundle too, and
the active bundle's files and active location are intact.

##### SpeechCli_CleanCommand_PreviousFlag_NothingToCleanUp_ExitsCleanly

**Scenario**: The built tool is run with `clean some-model --previous` for a model with nothing installed.

**Expected**: The exit code is `0` and the output names the model and the previous bundle.

##### CleanCommand_Run_MissingModelIdArgument_ThrowsArgumentException

##### CleanCommand_Run_ExtraArgument_ThrowsArgumentException

##### CleanCommand_Run_UnsupportedArgumentWithPreviousFlag_ThrowsArgumentException

**Scenario**: No id, more than one id, or an unsupported option (also next to `--previous`) is given.

**Expected**: An `ArgumentException` with no parameter name is thrown and no cleanup runs.

##### CleanCommand_Run_NullContext_ThrowsArgumentNullException

##### CleanCommand_Run_NullCatalog_ThrowsArgumentNullException

**Scenario**: The command is called with a `null` context or catalog.

**Expected**: An `ArgumentNullException` is thrown. These are null guards and carry no requirement.
