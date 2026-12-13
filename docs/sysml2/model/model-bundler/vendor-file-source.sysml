package ModelBundler_VendorFileSource {
    private import SoftwareItemMetadata::*;
    private import ModelBundler_VendorFileTransforms::*;

    part def VendorFileSource {
        doc /* Finds a local copy of each vendor file - the installed copy in the per-user model store for each of
             * the bundle's model ids, then the SHA-keyed cache, then an HTTPS download of the original URL into the
             * cache - and hashes every copy against its compiled SHA-256 pin before use. Every source-store path is
             * confined beneath the store root (a model id must be one safe directory name); a store model whose
             * active-bundle pointer is unreadable (locked) is an unavailable source and the next source is tried. A copy that differs from
             * its pin always fails; a file no source holds is reported as unavailable. A derived file is resolved
             * from its upstream file (an installed copy that already equals the derived pin is skipped): the pinned
             * transformation writes it into the cache's derived folder, and only bytes that equal the derived pin
             * are kept, so every build re-derives the file it ships. */

        metadata info : SoftwareInfo {
            sourceFiles = ("tools/ModelBundler/VendorFileSource.cs");
            testFiles = ("test/DemaConsulting.Speech.ModelBundler.Tests/VendorFileSourceTests.cs");
        }

        // Resolves the declared vendor files (original URL, pin and install path).
        dependency VendorFileSource to Speech_SpeechModelDownloadFile::SpeechModelDownloadFile;
        // Applies the transformation of a derived file.
        dependency VendorFileSource to VendorFileTransforms;
    }
}