package SpeechTextEn_TrainingRecord {
    private import SoftwareItemMetadata::*;
    private import ScalarValues::*;
    private import SpeechTextEn_FitSettings::*;

    attribute def RegularizationSettings {
        attribute lexical : Real;
        attribute structure : Real;
        attribute concept : Real;
        attribute bias : Real;
        attribute prior : Real;
    }

    attribute def RecipeSettings {
        attribute scale : Integer;
        attribute temperatureStep : Integer;
        attribute temperatureDivisor : Integer;
        attribute pruneThreshold : Integer;
        attribute naturalWeight : Integer;
        attribute lambdas : RegularizationSettings;
        attribute maxIterations : Integer;
        attribute tolerance : Real;
        attribute conceptsVersion : Integer;
    }

    attribute def GateThreshold {
        attribute set : String;
        attribute minAccuracyBasisPoints : Integer;
    }

    attribute def EvaluationSettings {
        attribute resamples : Integer;
        attribute confidencePercent : Integer;
        attribute bootstrapSeed : Integer;
        attribute marginRefits : Integer;
        attribute marginSeed : Integer;
        attribute gateThresholds : GateThreshold [1..*];
    }

    attribute def PriorRecord {
        attribute sha256 : String;
        attribute weightCount : Integer;
        attribute scale : Integer;
        attribute temperature : Real;
        attribute conceptsVersion : Integer;
        attribute taggerVersion : String;
        attribute featureSetVersion : Integer;
        attribute trainerVersion : Integer;
        attribute lambda : Real;
        attribute pruneThreshold : Integer;
        attribute naturalWeight : Integer;
        attribute dataSha256 : String;
        attribute lemmaCvCorrect : Integer;
        attribute lemmaCvRows : Integer;
        attribute lemmaCvBasisPoints : Integer;
    }

    attribute def TrainingInputs {
        attribute dataSha256 : String;
        attribute featuresSha256 : String;
        attribute taggerVersion : String;
        attribute featureSetVersion : Integer;
        attribute inventoryVersion : Integer;
        attribute trainerVersion : Integer;
        attribute conceptsVersion : Integer;
        attribute conceptsSha256 : String;
        attribute conceptPriorSha256 : String;
        attribute trainRows : Integer;
        attribute trainUsed : Integer;
        attribute trainSkippedUnaligned : Integer;
        attribute trainSkippedSingleCandidate : Integer;
        attribute devRows : Integer;
        attribute devUsed : Integer;
        attribute devSkippedUnaligned : Integer;
        attribute devSkippedSingleCandidate : Integer;
    }

    attribute def TrainingResult {
        attribute temperature : Real;
        attribute devNaturalCorrect : Integer;
        attribute devNaturalRows : Integer;
        attribute devAllCorrect : Integer;
        attribute devAllRows : Integer;
        attribute devNaturalNllMicro : Integer;
        attribute weightCount : Integer;
        attribute groupCount : Integer;
        attribute priorWeightCount : Integer;
        attribute unconvergedGroups : Integer;
        attribute maxGroupIterations : Integer;
        attribute slowestGroup : String;
        attribute imageBytes : Integer;
        attribute imageSha256 : String;
    }

    part def TrainingRecord {
        doc /* The fit recipe and the evaluation settings with their defaults and ranges (the evaluation settings hold
             * the bootstrap settings, the margin study's refits and seed and the fixed per-set gate floors), the block
             * that copies what the frozen concept prior file says about itself (file hash, size, scale, temperature and
             * its provenance: recipe, versions, the data hash of the rows it was fitted on and the held-out-lemma
             * cross-validation), what the training read (hashes, including the data of the headword fit, versions of
             * the tagger, feature set, inventory, trainer and concept catalog, row counts) and what it produced
             * (counts, groups, image hash), and the deterministic training.json text form (schema 5) that renders and
             * parses them. Also holds the RecipeSettings,
             * GateThreshold, EvaluationSettings, PriorRecord, TrainingInputs and TrainingResult records. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/DemaConsulting.Speech.Text.En.Trainer/TrainingSubsystem/TrainingRecord.cs");
            testFiles = ("test/DemaConsulting.Speech.Text.En.Trainer.Tests/TrainingSubsystem/TrainingRecordTests.cs");
            designFiles = ("docs/design/speech-text-en/training-subsystem/training-record.md");
            verificationFiles = ("docs/verification/speech-text-en/training-subsystem/training-record.md");
            requirementFiles = ("docs/reqstream/speech-text-en/training-subsystem/training-record.yaml");
        }

        attribute training : RecipeSettings;
        attribute evaluation : EvaluationSettings;
        attribute prior : PriorRecord;
        attribute inputs : TrainingInputs;
        attribute result : TrainingResult;

        // Renders and parses the recipe that FitSettings defines.
        dependency TrainingRecord to FitSettings;
    }
}
