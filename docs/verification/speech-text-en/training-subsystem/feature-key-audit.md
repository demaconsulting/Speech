### FeatureKeyAudit Verification

#### Verification Approach

`FeatureKeyAudit` (with `FeatureRecorder`) is verified by automated unit tests in
`test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/FeatureKeyAuditTests.cs`. A collision between two
different real features cannot be found on demand, so the collision test crafts one: two recorded features with one key
and different identities are handed to the audit directly. The recorder is verified against the real extractor: one
sentence is prepared with the embedded inventory, its features are extracted with a recorder, and the recorded keys are
compared with the keys the extractor itself wrote to its buffer. Nothing is mocked.

#### Test Environment

- **Framework**: xUnit v3 running under the .NET SDK
- **Execution**: `dotnet test` invoked by `build.ps1` and the CI pipeline
- **Project**: `test/DemaConsulting.Speech.Text.En.Trainer.Tests`
- **Isolation**: each test builds its own audit; no file is used

#### Acceptance Criteria

- **Key collision**: adding a second feature with the key `0xDEADBEEF` and another identity throws
  `InvalidDataException` whose message contains the group name `lead`, `0xDEADBEEF` and both features as `template` and
  `arguments` (`3, 7` and `9, 0`).
- **Repeated feature**: adding the same feature twice and one different feature with another key gives 2 keys and no
  exception.
- **Key kinds**: the bias, a word, a class, a target-tag and a concept template give the families `Bias`, `Lexical`,
  `Structure`, `Pos` and `Concept`; a key never added throws `KeyNotFoundException`; a null scope throws
  `ArgumentNullException`.
- **Recording**: the recorded keys equal the extractor's buffer keys in order, their count equals the extractor's count,
  the number of distinct keys equals the audit's key count, no collision is reported, and the first feature is the bias.

#### Test Scenarios

##### Key collision

**Test**: `FeatureKeyAudit_Add_DifferentFeaturesWithOneKey_ThrowsNamingBoth`

##### Repeated feature

**Test**: `FeatureKeyAudit_Add_SameFeatureRepeated_IsNotACollision`

##### Key kinds

**Test**: `FeatureKeyAudit_KindOf_RecordedKeys_FollowTheTemplateFamily`

##### Recording

**Test**: `FeatureRecorder_Observe_RealExtraction_RecordsEveryFeatureInOrderWithoutCollisions`

The sentence `They will lead the team today.` with the target `lead` is prepared with its classifier context and
extracted with the embedded concept catalog. The test shows that the recorder keeps what the extractor writes; it does
not prove that no two features of any sentence collide, which is why the trainer audits every group of the real data
when it trains.
