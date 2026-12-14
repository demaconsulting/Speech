using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Tests.ModelManagementSubsystem;

/// <summary>
///     Unit tests for the <see cref="SpeechModelStore"/> class.
/// </summary>
public sealed class SpeechModelStoreTests : IDisposable
{
    /// <summary>A scratch root directory unique to this test instance, cleaned up on dispose.</summary>
    private readonly string _testRoot;

    /// <summary>
    ///     Initializes a fresh, unique scratch directory for each test.
    /// </summary>
    public SpeechModelStoreTests()
    {
        _testRoot = Path.Join(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    /// <summary>
    ///     Deletes the scratch directory tree created for this test instance.
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
            {
                Directory.Delete(_testRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup only; a leftover temp directory does not fail the test.
        }
    }

    /// <summary>
    ///     Proves that a store constructed with no options resolves its root under the per-user
    ///     LocalApplicationData folder, per this library's default storage location.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Constructor_NoOptions_ResolvesUnderLocalApplicationData()
    {
        // Arrange & Act
        var store = new SpeechModelStore();

        // Assert
        var expectedRoot = Path.Join(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DemaConsulting.Speech",
            "Models");
        Assert.Equal(expectedRoot, store.RootPath);
    }

    /// <summary>
    ///     Proves that a host-supplied root path override is used verbatim instead of the default
    ///     LocalApplicationData location.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Constructor_RootPathOverride_UsesOverrideVerbatim()
    {
        // Arrange & Act
        var store = new SpeechModelStore(new SpeechModelStoreOptions { RootPathOverride = _testRoot });

        // Assert
        Assert.Equal(_testRoot, store.RootPath);
    }

    /// <summary>
    ///     Proves that a model with no staged/installed content reports as not installed.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsInstalled_NoInstall_ReturnsFalse()
    {
        // Arrange
        var store = NewStore();

        // Act & Assert
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a first install swap creates current/ and a valid manifest without any
    ///     prior current/ to replace.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_FirstInstall_CreatesCurrentAndManifest()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");

        // Act
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);

        // Assert
        Assert.True(store.IsInstalled("model-a"));
        var installedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");
        Assert.Equal("hello", File.ReadAllText(installedFile));
    }

    /// <summary>
    ///     Proves that a completed install leaves no empty <c>.tmp</c> staging root behind.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_RemovesEmptyStagingRoot()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");

        // Act
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);

        // Assert
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory("model-a"), ".tmp")));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a staging root still holding another operation's directory is left alone.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_OtherOperationStaging_KeepsStagingRoot()
    {
        // Arrange
        var store = NewStore();
        var (otherOperation, otherStaging) = BeginStagingWithFile(store, "model-a", "other.bin", "x");
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");

        // Act
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);

        // Assert
        Assert.NotEqual(otherOperation, operationId);
        Assert.True(Directory.Exists(otherStaging));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that installing a second bundle makes its content the active content, keeps the first bundle as the
    ///     previous one, and leaves no 0.3.x <c>current.replaced-*</c> directory behind.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_SecondInstall_ActivatesNewContentAndKeepsPrevious()
    {
        // Arrange: perform a first, successful install
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        var firstFolder = store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);

        // Act: perform a second install (repair/re-download) beside the first
        var (secondOperationId, secondStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");
        var secondFolder = store.CompleteInstall("model-a", secondOperationId, secondStaging, 9);

        // Assert: the new content is active, the old bundle is retained for rollback, and nothing was renamed aside
        var installedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");
        Assert.Equal("version-2", File.ReadAllText(installedFile));
        Assert.True(store.IsInstalled("model-a"));
        Assert.NotEqual(firstFolder, secondFolder);
        Assert.Equal("bundles/" + firstFolder, store.ResolveActive("model-a")!.PreviousLocation);
        Assert.Equal(
            "version-1",
            File.ReadAllText(Path.Join(store.GetModelDirectory("model-a"), "bundles", firstFolder, "payload.bin")));
        Assert.Empty(Directory.EnumerateDirectories(store.GetModelDirectory("model-a"), "current.replaced-*"));
    }

    /// <summary>
    ///     Proves that staging a repair download leaves the installed current/ content and its
    ///     installed state untouched until the swap.
    /// </summary>
    [Fact]
    public void SpeechModelStore_BeginStaging_ExistingCurrent_LeavesInstalledContentUntouched()
    {
        // Arrange: perform a first, successful install
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);

        // Act: stage a repair download without completing it
        BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");

        // Assert: the installed content is unchanged and still reports as installed
        var installedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");
        Assert.Equal("version-1", File.ReadAllText(installedFile));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that current/ present without a valid manifest (simulating a crash between the
    ///     swap and the manifest write) is honestly reported as not installed rather than
    ///     falsely "installed".
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsInstalled_CurrentWithoutManifest_ReturnsFalse()
    {
        // Arrange: create current/ directly, bypassing CompleteInstall, so no manifest exists
        var store = NewStore();
        Directory.CreateDirectory(store.GetCurrentDirectory("model-a"));

        // Act & Assert
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a manifest file containing malformed JSON is treated as "not installed"
    ///     rather than throwing, per <see cref="SpeechModelStore.TryReadManifest"/>'s documented
    ///     contract.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsInstalled_ManifestIsMalformedJson_ReturnsFalse()
    {
        // Arrange: create current/ and a manifest file that is not valid JSON
        var store = NewStore();
        Directory.CreateDirectory(store.GetCurrentDirectory("model-a"));
        var manifestPath = Path.Join(store.GetModelDirectory("model-a"), "install-manifest.json");
        File.WriteAllText(manifestPath, "not valid json");

        // Act & Assert
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a manifest file this process is denied read access to is treated as "not
    ///     installed" rather than letting <see cref="UnauthorizedAccessException"/> escape from
    ///     <see cref="SpeechModelStore.IsInstalled"/>.
    /// </summary>
    /// <remarks>
    ///     Denying read access via an explicit ACL deny-rule is only reliably reproducible on
    ///     Windows, so this test is skipped elsewhere rather than asserting platform-specific
    ///     behavior that would not hold.
    /// </remarks>
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void SpeechModelStore_IsInstalled_ManifestReadAccessDenied_ReturnsFalse()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("ACL-based read-access denial is only reliably reproducible on Windows.");
        }

        // Arrange: create current/ and a manifest file this process is denied read access to
        var store = NewStore();
        Directory.CreateDirectory(store.GetCurrentDirectory("model-a"));
        var manifestPath = Path.Join(store.GetModelDirectory("model-a"), "install-manifest.json");
        File.WriteAllText(
            manifestPath,
            """{"TotalSizeBytes":5,"InstalledAtUtc":"2026-01-01T00:00:00+00:00"}""");

        var fileInfo = new FileInfo(manifestPath);
        var acl = fileInfo.GetAccessControl();
        var user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
        var denyRule = new System.Security.AccessControl.FileSystemAccessRule(
            user, System.Security.AccessControl.FileSystemRights.Read, System.Security.AccessControl.AccessControlType.Deny);
        acl.SetAccessRule(denyRule);
        fileInfo.SetAccessControl(acl);
        try
        {
            // Act & Assert
            Assert.False(store.IsInstalled("model-a"));
        }
        finally
        {
            // Restore access so the scratch directory can be cleaned up on test disposal
            var restoreAcl = fileInfo.GetAccessControl();
            restoreAcl.RemoveAccessRule(denyRule);
            fileInfo.SetAccessControl(restoreAcl);
        }
    }

    /// <summary>
    ///     Proves that a leftover <c>.tmp/*</c> staging directory from a prior interrupted attempt
    ///     is removed by <see cref="SpeechModelStore.CleanUpLeftovers(string)"/>.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_LeftoverTmpDirectory_IsRemoved()
    {
        // Arrange
        var store = NewStore();
        var (_, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");
        Assert.True(Directory.Exists(stagingDirectory));

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.False(Directory.Exists(stagingDirectory));
    }

    /// <summary>
    ///     Proves that beginning an install over an installed model stages elsewhere and leaves the
    ///     installed current/ content and manifest untouched until the swap.
    /// </summary>
    [Fact]
    public void SpeechModelStore_BeginInstall_ExistingInstall_LeavesCurrentUntouchedDuringStaging()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);

        // Act: stage a second version but do not complete it
        var (_, secondStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");

        // Assert
        Assert.NotEqual(store.GetCurrentDirectory("model-a"), secondStaging);
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that <see cref="SpeechModelStore.CleanUpLeftovers(string)"/> removes a superseded
    ///     <c>current.replaced-*</c> directory while leaving the installed content intact.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_ReplacedDirectory_IsRemovedAndCurrentKept()
    {
        // Arrange
        var store = NewStore();
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, staging, 5);
        var replaced = Path.Join(store.GetModelDirectory("model-a"), "current.replaced-old");
        Directory.CreateDirectory(replaced);
        File.WriteAllText(Path.Join(replaced, "stale.bin"), "stale");

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.False(Directory.Exists(replaced));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that uninstalling an installed model removes current/ and the manifest, and
    ///     the model reports as not installed afterward.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_InstalledModel_RemovesCurrentAndManifest()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);
        Assert.True(store.IsInstalled("model-a"));

        // Act
        store.Uninstall("model-a");

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(Directory.Exists(store.GetCurrentDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that uninstalling a model with no installed content is a harmless no-op.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_NotInstalled_DoesNotThrow()
    {
        // Arrange
        var store = NewStore();

        // Act & Assert
        var exception = Record.Exception(() => store.Uninstall("model-a"));
        Assert.Null(exception);
    }

    /// <summary>
    ///     Proves that uninstalling a model whose current/ directory contains a file with an open,
    ///     exclusive handle throws <see cref="SpeechModelStoreException"/> rather than silently
    ///     succeeding or crashing with a raw I/O exception.
    /// </summary>
    /// <remarks>
    ///     Windows enforces exclusive-delete semantics for a file opened without
    ///     <see cref="FileShare.Delete"/>, so this scenario is only reliably reproducible on
    ///     Windows; POSIX platforms generally allow removal of open files, so the test is skipped
    ///     elsewhere rather than asserting platform-specific behavior that would not hold.
    /// </remarks>
    [Fact]
    public void SpeechModelStore_Uninstall_OpenFileHandleInCurrent_ThrowsSpeechModelStoreException()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Exclusive-delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange: install a model, then hold an exclusive handle open into current/
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);
        var lockedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");

        using var handle = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));

        // Assert: the half-failed uninstall must not read as installed
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a failure deleting the legacy install-manifest sidecar file (rather than a bundle folder) is
    ///     also wrapped in <see cref="SpeechModelStoreException"/>, per
    ///     <see cref="SpeechModelStore.Uninstall"/>'s documented contract, instead of letting a
    ///     raw <see cref="UnauthorizedAccessException"/> escape.
    /// </summary>
    /// <remarks>
    ///     Deleting a read-only file reliably throws <see cref="UnauthorizedAccessException"/> on
    ///     Windows; POSIX platforms govern delete permission through the containing directory
    ///     rather than the file's own read-only attribute, so this scenario is skipped elsewhere
    ///     rather than asserting platform-specific behavior that would not hold.
    /// </remarks>
    [Fact]
    public void SpeechModelStore_Uninstall_ManifestDeleteFails_ThrowsSpeechModelStoreException()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Read-only-file delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange: a legacy install, then mark its manifest file read-only so deleting it fails
        var store = NewStore();
        var manifestPath = InstallLegacy(store, "model-a");
        File.SetAttributes(manifestPath, FileAttributes.ReadOnly);

        try
        {
            // Act & Assert
            Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));
        }
        finally
        {
            // Restore write access so the scratch directory can be cleaned up on test disposal
            File.SetAttributes(manifestPath, FileAttributes.Normal);
        }
    }

    /// <summary>
    ///     Proves that <c>"."</c> and <c>".."</c> model ids are rejected, even though neither
    ///     contains a character <see cref="Path.GetInvalidFileNameChars"/> itself flags - both
    ///     are reserved relative-path segments that <see cref="Path.Join(string,string)"/> would
    ///     otherwise silently normalize into escaping this model's own directory under
    ///     <see cref="SpeechModelStore.RootPath"/> entirely.
    /// </summary>
    /// <param name="modelId">The dot-segment model id to reject.</param>
    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public void SpeechModelStore_GetModelDirectory_DotSegmentModelId_ThrowsArgumentException(string modelId)
    {
        // Arrange
        var store = NewStore();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => store.GetModelDirectory(modelId));
    }

    /// <summary>
    ///     Proves that a field-less <c>{}</c> manifest, which deserializes to default values, is
    ///     treated as malformed and the model reported as not installed.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsInstalled_ManifestIsEmptyJsonObject_ReturnsFalse()
    {
        // Arrange
        var store = NewStore();
        Directory.CreateDirectory(store.GetCurrentDirectory("model-a"));
        var manifestPath = Path.Join(store.GetModelDirectory("model-a"), "install-manifest.json");
        File.WriteAllText(manifestPath, "{}");

        // Act & Assert
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that when publishing a new bundle fails (here because the staging directory does not exist) the
    ///     previously installed bundle stays active, installed and untouched.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_MoveFails_KeepsPreviousBundleActive()
    {
        // Arrange: a successful first install
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var activeBefore = store.ResolveActive("model-a")!.Location;
        var missingStaging = Path.Join(store.GetModelDirectory("model-a"), ".tmp", "op-2");

        // Act: a staging directory that does not exist makes the publishing step fail
        Assert.ThrowsAny<IOException>(() =>
            store.CompleteInstall("model-a", "op-2", missingStaging, 9));

        // Assert: the original bundle is still the active one and the model is still installed
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal(activeBefore, store.ResolveActive("model-a")!.Location);
        var installedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");
        Assert.Equal("version-1", File.ReadAllText(installedFile));
    }

    /// <summary>
    ///     Proves that a failed second install leaves the previous bundle's manifest byte-for-byte unchanged.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_SecondInstallFails_LeavesPreviousManifestUnchanged()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var manifestPath = Path.Join(store.GetCurrentDirectory("model-a"), ".bundle-manifest.json");
        var manifestBefore = File.ReadAllText(manifestPath);
        var missingStaging = Path.Join(store.GetModelDirectory("model-a"), ".tmp", "op-2");

        // Act
        Assert.ThrowsAny<IOException>(() => store.CompleteInstall("model-a", "op-2", missingStaging, 123));

        // Assert
        Assert.Equal(manifestBefore, File.ReadAllText(manifestPath));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a second install records its own bundle manifest (size and install time) in the new bundle.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_SecondInstall_WritesNewBundleManifest()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var (secondOperationId, secondStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");

        // Act
        store.CompleteInstall("model-a", secondOperationId, secondStaging, 77);

        // Assert
        Assert.Equal(77, store.ResolveActive("model-a")!.Manifest!.TotalSizeBytes);
    }

    /// <summary>
    ///     Proves that uninstalling leaves another operation's live <c>.tmp</c> staging directory alone.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_LiveStagingDirectory_IsLeftAlone()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var (_, liveStaging) = BeginStagingWithFile(store, "model-a", "other.bin", "x");

        // Act
        store.Uninstall("model-a");

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.True(Directory.Exists(liveStaging));
    }

    /// <summary>
    ///     Proves that uninstalling removes superseded <c>current.replaced-*</c> directories.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_ReplacedDirectories_AreRemoved()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var replaced = Path.Join(store.GetModelDirectory("model-a"), "current.replaced-old");
        Directory.CreateDirectory(replaced);

        // Act
        store.Uninstall("model-a");

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(Directory.Exists(replaced));
    }

    /// <summary>
    ///     Proves that a failed legacy-manifest delete during uninstall leaves the model fully installed (nothing is
    ///     half removed), because the markers are removed before any folder.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_ManifestDeleteFails_LeavesModelInstalled()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Read-only-file delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange
        var store = NewStore();
        var manifestPath = InstallLegacy(store, "model-a");
        File.SetAttributes(manifestPath, FileAttributes.ReadOnly);

        try
        {
            // Act
            Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));

            // Assert
            Assert.True(store.IsInstalled("model-a"));
            Assert.True(File.Exists(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        }
        finally
        {
            File.SetAttributes(manifestPath, FileAttributes.Normal);
        }
    }

    /// <summary>
    ///     Proves that a failed asynchronous uninstall reports its failure through the task and leaves the model
    ///     reading as not installed.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_UninstallAsync_OpenFileHandleInCurrent_FaultsWithSpeechModelStoreException()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Exclusive-delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);
        var lockedFile = Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin");
        using var handle = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var task = store.UninstallAsync("model-a", TestContext.Current.CancellationToken);

        // Assert
        await Assert.ThrowsAsync<SpeechModelStoreException>(() => task);
        Assert.False(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a leftover staging directory that cannot be removed does not make cleanup throw.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_LockedLeftoverDirectory_DoesNotThrow()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Exclusive-delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange
        var store = NewStore();
        var (_, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");
        using var handle = new FileStream(
            Path.Join(stagingDirectory, "payload.bin"), FileMode.Open, FileAccess.Read, FileShare.Read);

        // Act
        var exception = Record.Exception(() => store.CleanUpLeftovers("model-a"));

        // Assert
        Assert.Null(exception);
        Assert.True(Directory.Exists(stagingDirectory));
    }

    /// <summary>
    ///     Proves that a pointer that cannot be replaced after the bundle is published makes the install throw and
    ///     leaves the previous bundle active and usable, with the published bundle complete but inactive.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_PointerWriteFails_ThrowsAndKeepsPreviousActive()
    {
        // Arrange: a legacy install is active; a directory occupying the pointer path makes the pointer write fail
        var store = NewStore();
        InstallLegacy(store, "model-a");
        Directory.CreateDirectory(Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json"));
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");

        // Act
        var exception = Record.Exception(() => store.CompleteInstall("model-a", operationId, stagingDirectory, 5));

        // Assert: the failure is reported, the legacy install is still the active one, no temp file is left behind
        Assert.IsType<SpeechModelStoreException>(exception);
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal("current", store.ResolveActive("model-a")!.Location);
        Assert.Equal("legacy", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Empty(Directory.EnumerateFiles(store.GetModelDirectory("model-a"), "active-bundle.json.tmp-*"));
        Assert.Single(Directory.EnumerateDirectories(Path.Join(store.GetModelDirectory("model-a"), "bundles")));
    }

    /// <summary>
    ///     Proves that an invalid-file-name-character model id is rejected before anything is created on disk.
    /// </summary>
    [Fact]
    public void SpeechModelStore_GetModelDirectory_InvalidCharacterModelId_ThrowsAndCreatesNothing()
    {
        // Arrange
        var store = NewStore();
        var modelId = "a" + '\0' + "b";

        // Act & Assert
        Assert.Throws<ArgumentException>(() => store.GetModelDirectory(modelId));
        Assert.Throws<ArgumentException>(() => store.BeginStaging(modelId));
        Assert.Throws<ArgumentException>(() => store.Uninstall(modelId));
        Assert.Empty(Directory.GetFileSystemEntries(_testRoot));
    }

    /// <summary>
    ///     Proves that an unsafe operation id or a staging directory outside the model's <c>.tmp</c> area is
    ///     rejected without touching installed content.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_UnsafeOperationIdOrForeignStaging_ThrowsArgumentException()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");
        var foreign = Path.Join(_testRoot, "elsewhere");
        Directory.CreateDirectory(foreign);

        // Act & Assert
        Assert.Throws<ArgumentException>(() => store.CompleteInstall("model-a", "..", stagingDirectory, 1));
        Assert.Throws<ArgumentException>(() => store.CompleteInstall("model-a", "a/b", stagingDirectory, 1));
        Assert.Throws<ArgumentException>(() => store.CompleteInstall("model-a", operationId, foreign, 1));
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that completing one operation with the staging directory of a different operation of the same model
    ///     is rejected before any filesystem change, leaving both staging directories and installed content intact.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_OtherOperationStaging_ThrowsArgumentExceptionAndTouchesNothing()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var (operationA, stagingA) = BeginStagingWithFile(store, "model-a", "payload.bin", "operation-a");
        var (_, stagingB) = BeginStagingWithFile(store, "model-a", "payload.bin", "operation-b");

        // Act
        var exception = Assert.Throws<ArgumentException>(() => store.CompleteInstall("model-a", operationA, stagingB, 1));

        // Assert
        Assert.Equal("stagingDirectory", exception.ParamName);
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Equal("operation-a", File.ReadAllText(Path.Join(stagingA, "payload.bin")));
        Assert.Equal("operation-b", File.ReadAllText(Path.Join(stagingB, "payload.bin")));
    }

    /// <summary>
    ///     Proves that a directory nested inside the operation's staging directory is not accepted as its staging
    ///     directory, and that nothing is changed.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_NestedStagingDescendant_ThrowsArgumentException()
    {
        // Arrange
        var store = NewStore();
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "operation");
        var nested = Path.Join(staging, "nested");
        Directory.CreateDirectory(nested);

        // Act
        var exception = Assert.Throws<ArgumentException>(() => store.CompleteInstall("model-a", operationId, nested, 1));

        // Assert
        Assert.Equal("stagingDirectory", exception.ParamName);
        Assert.False(store.IsInstalled("model-a"));
        Assert.True(Directory.Exists(nested));
        Assert.Equal("operation", File.ReadAllText(Path.Join(staging, "payload.bin")));
    }

    /// <summary>
    ///     Proves that beginning staging creates a fresh, empty, unique staging directory inside the model's
    ///     <c>.tmp</c> area, including when several operations begin concurrently.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_BeginStaging_ConcurrentCalls_CreateUniqueEmptyDirectories()
    {
        // Arrange
        var store = NewStore();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(
            () => store.BeginStaging("model-a"),
            TestContext.Current.CancellationToken)));

        // Assert
        Assert.Equal(16, results.Select(r => r.StagingDirectory).Distinct().Count());
        Assert.All(results, r =>
        {
            Assert.True(Directory.Exists(r.StagingDirectory));
            Assert.Empty(Directory.GetFileSystemEntries(r.StagingDirectory));
            Assert.StartsWith(Path.Join(store.GetModelDirectory("model-a"), ".tmp") + Path.DirectorySeparatorChar, r.StagingDirectory);
        });
    }

    /// <summary>
    ///     Proves that abandoning a staging directory deletes it and leaves installed content untouched.
    /// </summary>
    [Fact]
    public void SpeechModelStore_AbandonStaging_StagingDirectory_IsDeletedAndCurrentKept()
    {
        // Arrange
        var store = NewStore();
        var (firstOperationId, firstStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-1");
        store.CompleteInstall("model-a", firstOperationId, firstStaging, 9);
        var (_, staging) = BeginStagingWithFile(store, "model-a", "partial.bin", "x");

        // Act
        SpeechModelStore.AbandonStaging(staging);

        // Assert
        Assert.False(Directory.Exists(staging));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a whitespace-only root path override falls back to the default root.
    /// </summary>
    /// <param name="whitespaceOverride">A whitespace-only override.</param>
    [Theory]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData(" \r\n ")]
    public void SpeechModelStore_Constructor_WhitespaceRootPathOverride_UsesDefaultRoot(string whitespaceOverride)
    {
        // Arrange
        var options = new SpeechModelStoreOptions { RootPathOverride = whitespaceOverride };

        // Act
        var store = new SpeechModelStore(options);

        // Assert
        Assert.Equal(new SpeechModelStore().RootPath, store.RootPath);
    }

    /// <summary>
    ///     Proves that a null or empty root path override falls back to the default root.
    /// </summary>
    /// <param name="emptyOverride">A null or empty override.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SpeechModelStore_Constructor_NullOrEmptyRootPathOverride_UsesDefaultRoot(string? emptyOverride)
    {
        // Arrange
        var options = new SpeechModelStoreOptions { RootPathOverride = emptyOverride };

        // Act
        var store = new SpeechModelStore(options);

        // Assert
        Assert.Equal(new SpeechModelStore().RootPath, store.RootPath);
    }

    /// <summary>
    ///     Proves that a root path override containing non-whitespace characters surrounded by whitespace
    ///     is still treated as a real override (the boundary of the whitespace-only rule) and used verbatim.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Constructor_PaddedRootPathOverride_UsesOverrideVerbatim()
    {
        // Arrange
        var paddedRoot = " " + _testRoot + " ";
        var options = new SpeechModelStoreOptions { RootPathOverride = paddedRoot };

        // Act
        var store = new SpeechModelStore(options);

        // Assert
        Assert.Equal(paddedRoot, store.RootPath);
    }

    /// <summary>
    ///     Proves that an invalid model id is rejected by <see cref="SpeechModelStore.Uninstall"/>.
    /// </summary>
    /// <param name="modelId">The invalid model id.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    public void SpeechModelStore_Uninstall_InvalidModelId_ThrowsArgumentException(string modelId)
    {
        // Arrange
        var store = NewStore();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => store.Uninstall(modelId));
    }

    /// <summary>
    ///     Proves that the asynchronous uninstall removes current/ and the manifest like the synchronous one.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_UninstallAsync_InstalledModel_RemovesCurrentAndManifest()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);

        // Act
        await store.UninstallAsync("model-a", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(Directory.Exists(store.GetCurrentDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that the asynchronous uninstall rejects an invalid id at the call site and honors a canceled token
    ///     without removing anything.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_UninstallAsync_InvalidIdAndCanceledToken_AreRejected()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert
        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.UninstallAsync("..", TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.UninstallAsync("model-a", cts.Token));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that the asynchronous leftover cleanup honors a canceled token without deleting anything.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_CleanUpLeftoversAsync_CanceledToken_ThrowsWithoutDeleting()
    {
        // Arrange
        var store = NewStore();
        var (_, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.CleanUpLeftoversAsync("model-a", cts.Token));
        Assert.True(Directory.Exists(stagingDirectory));
    }

    /// <summary>
    ///     Proves that the asynchronous leftover cleanup removes a leftover staging directory and rejects an invalid id.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_CleanUpLeftoversAsync_LeftoverTmpDirectory_IsRemoved()
    {
        // Arrange
        var store = NewStore();
        var (_, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");

        // Act
        await store.CleanUpLeftoversAsync("model-a", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(Directory.Exists(stagingDirectory));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => store.CleanUpLeftoversAsync("", TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that a null model id is rejected.
    /// </summary>
    [Fact]
    public void SpeechModelStore_GetModelDirectory_NullModelId_ThrowsArgumentNullException()
    {
        // Arrange
        var store = NewStore();

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => store.GetModelDirectory(null!));
    }

    /// <summary>
    ///     Proves that a model's partial-download directory is the <c>.partial</c> folder directly under its model
    ///     directory, beside (not inside) its installed and staging directories.
    /// </summary>
    [Fact]
    public void SpeechModelStore_GetPartialDirectory_ReturnsPartialUnderModelDirectory()
    {
        // Arrange
        var store = NewStore();

        // Act
        var partial = store.GetPartialDirectory("model-a");

        // Assert
        Assert.Equal(Path.Join(store.GetModelDirectory("model-a"), ".partial"), partial);
        Assert.False(Directory.Exists(partial));
    }

    /// <summary>
    ///     Proves that the leftover cleanup run before every download keeps the partial-download directory, so the
    ///     interrupted-download bytes it holds survive for the next attempt to resume.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_KeepsPartials()
    {
        // Arrange: a leftover staging directory and a partial download
        var store = NewStore();
        var (_, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");
        var partialFile = WritePartialFile(store, "model-a");

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.False(Directory.Exists(stagingDirectory));
        Assert.True(File.Exists(partialFile));
    }

    /// <summary>
    ///     Proves that uninstalling a model also removes its partial-download directory.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_RemovesPartials()
    {
        // Arrange
        var store = NewStore();
        var (operationId, stagingDirectory) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CompleteInstall("model-a", operationId, stagingDirectory, 5);
        WritePartialFile(store, "model-a");

        // Act
        store.Uninstall("model-a");

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(Directory.Exists(store.GetPartialDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that deleting the partial-download directory removes it and is a harmless no-op when it is absent.
    /// </summary>
    [Fact]
    public void SpeechModelStore_DeletePartialDirectory_RemovesPartialsAndToleratesAbsence()
    {
        // Arrange
        var store = NewStore();
        WritePartialFile(store, "model-a");

        // Act
        store.DeletePartialDirectory("model-a");
        store.DeletePartialDirectory("model-a");

        // Assert
        Assert.False(Directory.Exists(store.GetPartialDirectory("model-a")));
    }

    // ----- side-by-side bundles: layout, pointer, crash safety, migration, detection, retention -----

    /// <summary>
    ///     Proves that flipping the active-bundle pointer back and forth while a reader polls never lets the reader see
    ///     a partial pointer, a missing pointer or a model that reads as not installed: every observation is exactly
    ///     one of the two bundles. The flipping runs until the reader has made a fixed number of observations (and for
    ///     a minimum number of flips), so a loaded machine that starts the reader late cannot make the test vacuous.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_ActivateBundle_ConcurrentReader_NeverSeesPartialOrMissingPointer()
    {
        // Arrange: two complete bundles
        var store = NewStore();
        var folderA = Install(store, "model-a", "A");
        var folderB = Install(store, "model-a", "B");
        var directoryA = Path.Join(store.GetModelDirectory("model-a"), "bundles", folderA);
        var directoryB = Path.Join(store.GetModelDirectory("model-a"), "bundles", folderB);
        const int requiredObservations = 200;
        var flipping = true;
        var observationCount = 0;
        var observations = new List<(string Directory, bool Installed)>();

        // Act: one task flips, the other reads as fast as it can until the flipping is done
        var reader = Task.Run(
            () =>
            {
                while (Volatile.Read(ref flipping))
                {
                    observations.Add((store.GetCurrentDirectory("model-a"), store.IsInstalled("model-a")));
                    Volatile.Write(ref observationCount, observations.Count);
                }
            },
            TestContext.Current.CancellationToken);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        for (var flip = 0; flip < 300 || (Volatile.Read(ref observationCount) < requiredObservations && DateTime.UtcNow < deadline); flip++)
        {
            store.ActivateBundle("model-a", flip % 2 == 0 ? folderA : folderB);
        }

        Volatile.Write(ref flipping, false);
        await reader;

        // Assert
        Assert.True(observations.Count >= requiredObservations, $"Only {observations.Count} observations were made.");
        Assert.All(observations, observation =>
        {
            Assert.True(observation.Installed);
            Assert.True(
                observation.Directory == directoryA || observation.Directory == directoryB,
                $"Unexpected active directory '{observation.Directory}'.");
        });
    }

    /// <summary>
    ///     Proves that a pointer that is malformed, of an unknown schema, escapes the model folder, names a missing
    ///     bundle, or otherwise cannot be trusted is ignored: the legacy install is used when there is one and the model
    ///     reads as not installed otherwise; resolution never throws.
    /// </summary>
    /// <param name="pointerJson">The tampered pointer text.</param>
    [Theory]
    [InlineData("not json at all")]
    [InlineData("null")]
    [InlineData("""{"schemaVersion":2,"active":"bundles/x","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"../escape","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"bundles/../../escape","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"bundles/a/b","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"bundles\\x","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"/etc","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":"bundles/missing","previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":null,"previous":null,"pinned":false,"updatedAtUtc":"2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"schemaVersion":1,"active":5}""")]
    public void SpeechModelStore_ResolveActive_TamperedOrUnknownPointer_FallsBackToLegacyOrNotInstalled(string pointerJson)
    {
        // Arrange: first a model with no legacy install, then one with a legacy install, both with the bad pointer
        var store = NewStore();
        Directory.CreateDirectory(store.GetModelDirectory("none"));
        File.WriteAllText(Path.Join(store.GetModelDirectory("none"), "active-bundle.json"), pointerJson);
        InstallLegacy(store, "legacy");
        File.WriteAllText(Path.Join(store.GetModelDirectory("legacy"), "active-bundle.json"), pointerJson);

        // Act
        var noneInstalled = Record.Exception(() => store.IsInstalled("none"));
        var legacyActive = store.ResolveActive("legacy");

        // Assert
        Assert.Null(noneInstalled);
        Assert.False(store.IsInstalled("none"));
        Assert.Equal(store.GetLegacyCurrentDirectory("none"), store.GetCurrentDirectory("none"));
        Assert.NotNull(legacyActive);
        Assert.Equal("current", legacyActive.Location);
        Assert.Equal(store.GetLegacyCurrentDirectory("legacy"), store.GetCurrentDirectory("legacy"));
    }

    /// <summary>
    ///     Proves that a pointer naming a bundle folder that has no completeness marker (a partly removed or half
    ///     written bundle) is ignored and never reads as an installed bundle.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerNamesBundleWithoutMarker_ReadsAsNotInstalled()
    {
        // Arrange: a complete bundle, then its marker removed while the pointer still names it
        var store = NewStore();
        var folder = Install(store, "model-a", "A");
        File.Delete(Path.Join(store.GetModelDirectory("model-a"), "bundles", folder, ".bundle-manifest.json"));

        // Act & Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.Null(store.ResolveActive("model-a"));
    }

    /// <summary>
    ///     Proves the pointer file format: schema version, active and previous locations relative to the model folder,
    ///     the pinned flag and a time stamp.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ActivateBundle_WritesDocumentedPointerFormat()
    {
        // Arrange
        var store = NewStore();
        var folderA = Install(store, "model-a", "A");
        var folderB = Install(store, "model-a", "B");

        // Act
        using var document = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json")));

        // Assert
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("bundles/" + folderB, root.GetProperty("active").GetString());
        Assert.Equal("bundles/" + folderA, root.GetProperty("previous").GetString());
        Assert.False(root.GetProperty("pinned").GetBoolean());
        Assert.True(root.TryGetProperty("updatedAtUtc", out _));
    }

    /// <summary>
    ///     Proves that a crash while a bundle is still being staged (staging left behind, nothing published) leaves a
    ///     first install reading as not installed, and that the next install sweeps the leftover and succeeds.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_StagingLeftBehind_FirstInstall_ReadsNotInstalledThenInstalls()
    {
        // Arrange: an incomplete staging directory that was never published
        var store = NewStore();
        var (_, abandoned) = BeginStagingWithFile(store, "model-a", "payload.bin", "partial");
        Assert.False(store.IsInstalled("model-a"));

        // Act: the next install sweeps abandoned staging (as the downloader does) and installs normally
        store.SweepStaging("model-a");
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "complete");
        store.CompleteInstall("model-a", operationId, staging, 8);

        // Assert
        Assert.False(Directory.Exists(abandoned));
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal("complete", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that a crash while staging an upgrade leaves the active bundle active and usable.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_StagingLeftBehind_ExistingActive_StaysActiveAndUsable()
    {
        // Arrange
        var store = NewStore();
        Install(store, "model-a", "version-1");
        BeginStagingWithFile(store, "model-a", "payload.bin", "partial");

        // Act & Assert
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that a crash after the bundle was moved into place but before the pointer flipped leaves the old
    ///     bundle active, and the committed bundle complete and inactive (adoptable without downloading again).
    /// </summary>
    [Fact]
    public void SpeechModelStore_CommitBundle_WithoutActivate_ActiveStillOldBundleAndNewMatchesPins()
    {
        // Arrange
        var store = NewStore();
        var files = new[] { Pin("model.bin", 'a') };
        Install(store, "model-a", "version-1");
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "version-2");
        var folder = SpeechModelStore.GetBundleFolderName(files);

        // Act: only the first two steps of the install run (the "crash")
        store.CommitBundle("model-a", operationId, staging, folder, files, 9);

        // Assert
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Equal(SpeechModelStore.BundleSlotState.MatchesPins, store.InspectBundle("model-a", folder, files));
        Assert.Equal(
            SpeechModelStore.BundleSlotState.DiffersFromPins,
            store.InspectBundle("model-a", folder, [Pin("model.bin", 'b')]));
        Assert.Equal(SpeechModelStore.BundleSlotState.Absent, store.InspectBundle("model-a", "files-unknown", files));
    }

    /// <summary>
    ///     Proves that a committed but never activated first bundle is complete and verified, so it reads as installed
    ///     (resolved without a pointer, writing nothing) and activating it later writes the pointer.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CommitBundle_FirstInstallWithoutActivate_ResolvesCompleteBundleUntilActivated()
    {
        // Arrange
        var store = NewStore();
        var files = new[] { Pin("model.bin", 'a') };
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        var folder = SpeechModelStore.GetBundleFolderName(files);
        store.CommitBundle("model-a", operationId, staging, folder, files, 5);
        var pointerPath = Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json");

        // Act & Assert: installed through the fallback, and the reader wrote no pointer
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal(Path.Join(store.GetModelDirectory("model-a"), "bundles", folder), store.GetCurrentDirectory("model-a"));
        Assert.False(File.Exists(pointerPath));
        store.ActivateBundle("model-a", folder);
        Assert.True(File.Exists(pointerPath));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that publishing a bundle over a complete bundle of the same name is refused, and that staged content
    ///     containing the reserved manifest file name is rejected.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CommitBundle_DuplicateFolderOrReservedName_Throws()
    {
        // Arrange
        var store = NewStore();
        var files = new[] { Pin("model.bin", 'a') };
        var folder = SpeechModelStore.GetBundleFolderName(files);
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        store.CommitBundle("model-a", operationId, staging, folder, files, 5);
        var (secondOperation, secondStaging) = BeginStagingWithFile(store, "model-a", "payload.bin", "again");
        var (reservedOperation, reservedStaging) = BeginStagingWithFile(store, "model-a", ".bundle-manifest.json", "{}");

        // Act & Assert
        Assert.Throws<IOException>(() => store.CommitBundle("model-a", secondOperation, secondStaging, folder, files, 5));
        Assert.Throws<InvalidDataException>(() => store.CommitBundle("model-a", reservedOperation, reservedStaging, "other", files, 5));
        Assert.Equal("hello", File.ReadAllText(Path.Join(store.GetModelDirectory("model-a"), "bundles", folder, "payload.bin")));
    }

    /// <summary>
    ///     Proves that a leftover marker-less folder where a bundle should be published (a partly removed bundle) is
    ///     garbage that is replaced rather than blocking the install.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CommitBundle_FolderWithoutMarkerOfSameName_IsReplaced()
    {
        // Arrange
        var store = NewStore();
        var files = new[] { Pin("model.bin", 'a') };
        var folder = SpeechModelStore.GetBundleFolderName(files);
        var garbage = Path.Join(store.GetModelDirectory("model-a"), "bundles", folder);
        Directory.CreateDirectory(garbage);
        File.WriteAllText(Path.Join(garbage, "stale.bin"), "stale");
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "fresh");

        // Act
        store.CommitBundle("model-a", operationId, staging, folder, files, 5);

        // Assert
        Assert.False(System.IO.File.Exists(Path.Join(garbage, "stale.bin")));
        Assert.Equal(SpeechModelStore.BundleSlotState.MatchesPins, store.InspectBundle("model-a", folder, files));
    }

    /// <summary>
    ///     Proves that resolving a legacy (0.3.x) install writes nothing at all: no pointer, no lock, no moved or
    ///     modified file, for every query a host or the downloader may make.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_LegacyCurrent_ResolvesWithoutWritingAnything()
    {
        // Arrange
        var store = NewStore();
        InstallLegacy(store, "model-a");
        var descriptor = new SpeechModelDownloadDescriptor([Pin("test-model-v1.0-int8-b1.zip", 'a')]);
        var before = Snapshot(store.GetModelDirectory("model-a"));

        // Act
        var installed = store.IsInstalled("model-a");
        var directory = store.GetCurrentDirectory("model-a");
        _ = store.GetInstalledBundleNames("model-a");
        _ = store.IsOutdated("model-a", descriptor);

        // Assert
        Assert.True(installed);
        Assert.Equal(store.GetLegacyCurrentDirectory("model-a"), directory);
        Assert.Equal(before, Snapshot(store.GetModelDirectory("model-a")));
    }

    /// <summary>
    ///     Proves the migration: installing a new bundle over a legacy <c>current/</c> install leaves the legacy files
    ///     byte-identical in place, makes the new bundle active and records the legacy install as the previous bundle.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_OverLegacy_LegacyUntouchedAndBecomesPrevious()
    {
        // Arrange
        var store = NewStore();
        InstallLegacy(store, "model-a");
        var legacyBefore = Snapshot(store.GetLegacyCurrentDirectory("model-a"));
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "new");

        // Act
        var folder = store.CompleteInstall("model-a", operationId, staging, 3, [Pin("model.bin", 'a')]);

        // Assert
        var active = store.ResolveActive("model-a")!;
        Assert.Equal("bundles/" + folder, active.Location);
        Assert.Equal("current", active.PreviousLocation);
        Assert.Equal("new", System.IO.File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Equal(legacyBefore, Snapshot(store.GetLegacyCurrentDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that an installed bundle whose recorded pins equal the descriptor is current, and that a changed
    ///     checksum, an added file or a removed file each make it outdated.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsOutdated_RecordedPins_DetectsChangedAddedAndRemovedFiles()
    {
        // Arrange
        var store = NewStore();
        var installedFiles = new[] { Pin("model.bin", 'a'), Pin("tokens/vocab.txt", 'b') };
        Install(store, "model-a", "x", installedFiles);

        // Act & Assert
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor(installedFiles)));
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("tokens\\vocab.txt", 'b'), Pin("model.bin", 'a')])));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("model.bin", 'c'), Pin("tokens/vocab.txt", 'b')])));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([.. installedFiles, Pin("extra.bin", 'd')])));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([installedFiles[0]])));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("model.bin", 'a'), Pin("other/vocab.txt", 'b')])));
    }

    /// <summary>
    ///     Proves that recorded checksums compare without regard to letter case.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsOutdated_ChecksumCaseDiffers_IsNotOutdated()
    {
        // Arrange
        var store = NewStore();
        Install(store, "model-a", "x", [Pin("model.bin", 'a')]);
        var upperCase = new SpeechModelDownloadFile(
            new Uri("https://example.test/model.bin"), new string('A', 64), "model.bin");

        // Act & Assert
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([upperCase])));
    }

    /// <summary>
    ///     Proves that a model that is not installed is never outdated (it needs a first install, not an upgrade) and
    ///     that invalid arguments are rejected whatever the store state.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsOutdated_NotInstalledOrBadArguments_ReturnsFalseOrThrows()
    {
        // Arrange
        var store = NewStore();
        var descriptor = new SpeechModelDownloadDescriptor([Pin("model.bin", 'a')]);

        // Act & Assert
        Assert.False(store.IsOutdated("model-a", descriptor));
        Assert.Throws<ArgumentNullException>(() => store.IsOutdated("model-a", null!));
        Assert.Throws<ArgumentException>(() => store.IsOutdated("..", descriptor));
    }

    /// <summary>
    ///     Proves that a legacy install without recorded pins is judged by its <c>licenses/{bundle}/</c> metadata
    ///     folders: outdated when the descriptor names a bundle that is not installed, current when it is, and no
    ///     evidence (not outdated) when the descriptor names no bundle zip.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsOutdated_LegacyInstall_UsesBundleLicenseProbe()
    {
        // Arrange: a legacy install of bundle b1
        var store = NewStore();
        InstallLegacy(store, "model-a", bundleName: "test-model-v1.0-int8-b1");

        // Act & Assert
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("test-model-v1.0-int8-b1.zip", 'a')])));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("test-model-v1.0-int8-b2.zip", 'a')])));
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("model.bin", 'a')])));
        Assert.Equal(["test-model-v1.0-int8-b1"], store.GetInstalledBundleNames("model-a"));
    }

    /// <summary>
    ///     Proves that a hand-edited bundle manifest with null members is incomplete (the model reads as not installed)
    ///     and that detection never throws for it.
    /// </summary>
    [Fact]
    public void SpeechModelStore_IsOutdated_HandEditedManifestWithNulls_IsIncompleteAndNeverThrows()
    {
        // Arrange
        var store = NewStore();
        Install(store, "model-a", "x", [Pin("model.bin", 'a')]);
        File.WriteAllText(
            Path.Join(store.GetCurrentDirectory("model-a"), ".bundle-manifest.json"),
            """{"schemaVersion":1,"bundles":null,"files":[null,{"path":null,"sha256":null}],"totalSizeBytes":1,"installedAtUtc":"2026-01-01T00:00:00Z"}""");
        var descriptor = new SpeechModelDownloadDescriptor([Pin("model.bin", 'a')]);

        // Act
        var outdated = Record.Exception(() => store.IsOutdated("model-a", descriptor));
        var names = Record.Exception(() => store.GetInstalledBundleNames("model-a"));

        // Assert
        Assert.Null(outdated);
        Assert.Null(names);
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(store.IsOutdated("model-a", descriptor));
        Assert.Empty(store.GetInstalledBundleNames("model-a"));
    }

    /// <summary>
    ///     Proves that the bundle names recorded for a bundled install are reported sorted, and that a model with no
    ///     install reports none.
    /// </summary>
    [Fact]
    public void SpeechModelStore_GetInstalledBundleNames_RecordedBundles_AreSortedAndEmptyWhenNotInstalled()
    {
        // Arrange
        var store = NewStore();
        Install(
            store,
            "model-a",
            "x",
            [Pin("beta-model-int8-b2.zip", 'a'), Pin("alpha-model-int8-b1.zip", 'b')]);

        // Act & Assert
        Assert.Equal(["alpha-model-int8-b1", "beta-model-int8-b2"], store.GetInstalledBundleNames("model-a"));
        Assert.Empty(store.GetInstalledBundleNames("model-b"));
    }

    /// <summary>
    ///     Proves that a pinned active bundle is never reported outdated, so it is never upgraded automatically.
    /// </summary>
    [Fact]
    public void SpeechModelStore_RollBack_SwapsActiveAndPrevious_PinsAndOutdatedFalse()
    {
        // Arrange: bundle one, then bundle two (outdated relative to nothing; pins differ from the descriptor below)
        var store = NewStore();
        var first = Install(store, "model-a", "version-1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "version-2", [Pin("model.bin", 'b')]);
        var newest = new SpeechModelDownloadDescriptor([Pin("model.bin", 'c')]);
        Assert.True(store.IsOutdated("model-a", newest));

        // Act
        var rolledBackTo = store.RollBack("model-a");

        // Assert: version one is active, version two is the previous bundle, and the pin suppresses upgrades
        Assert.Equal(first, rolledBackTo);
        var active = store.ResolveActive("model-a")!;
        Assert.Equal("bundles/" + first, active.Location);
        Assert.Equal("bundles/" + second, active.PreviousLocation);
        Assert.True(active.Pinned);
        Assert.Equal("version-1", System.IO.File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.False(store.IsOutdated("model-a", newest));
    }

    /// <summary>
    ///     Proves that rolling back needs a complete previous bundle: with none, or with a previous bundle whose marker
    ///     is gone, it throws and changes nothing.
    /// </summary>
    [Fact]
    public void SpeechModelStore_RollBack_NoCompletePrevious_Throws()
    {
        // Arrange: a single bundle has no previous
        var store = NewStore();
        var first = Install(store, "model-a", "version-1", [Pin("model.bin", 'a')]);
        var exceptionWithoutPrevious = Record.Exception(() => store.RollBack("model-a"));

        // Act: a second bundle makes the first the previous one, then the first loses its marker
        Install(store, "model-a", "version-2", [Pin("model.bin", 'b')]);
        System.IO.File.Delete(Path.Join(store.GetModelDirectory("model-a"), "bundles", first, ".bundle-manifest.json"));
        var exceptionWithBrokenPrevious = Record.Exception(() => store.RollBack("model-a"));

        // Assert
        Assert.IsType<SpeechModelStoreException>(exceptionWithoutPrevious);
        Assert.IsType<SpeechModelStoreException>(exceptionWithBrokenPrevious);
        Assert.Equal("version-2", System.IO.File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Throws<SpeechModelStoreException>(() => new SpeechModelStore(new SpeechModelStoreOptions { RootPathOverride = _testRoot }).RollBack("model-never"));
    }

    /// <summary>
    ///     Proves the retention policy: after an install only the active bundle and the previous one remain.
    /// </summary>
    [Fact]
    public void SpeechModelStore_PruneBundles_KeepsActiveAndPreviousOnly()
    {
        // Arrange
        var store = NewStore();
        var first = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);

        // Act: the third install prunes the oldest bundle
        var third = Install(store, "model-a", "3", [Pin("model.bin", 'c')]);

        // Assert
        Assert.Equal(
            new[] { second, third }.Order(StringComparer.Ordinal),
            BundleFolders(store, "model-a"));
        Assert.DoesNotContain(first, BundleFolders(store, "model-a"));
        Assert.Equal("bundles/" + second, store.ResolveActive("model-a")!.PreviousLocation);
    }

    /// <summary>
    ///     Proves that a legacy install is kept as the previous bundle through the first upgrade and removed only after
    ///     the second one (together with its manifest).
    /// </summary>
    [Fact]
    public void SpeechModelStore_CompleteInstall_ThreeGenerations_RemovesLegacyOnlyAfterSecondUpgrade()
    {
        // Arrange
        var store = NewStore();
        InstallLegacy(store, "model-a");
        var legacyDirectory = store.GetLegacyCurrentDirectory("model-a");
        var legacyManifest = Path.Join(store.GetModelDirectory("model-a"), "install-manifest.json");

        // Act & Assert: first upgrade keeps it, second removes it
        Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        Assert.True(Directory.Exists(legacyDirectory));
        Assert.True(System.IO.File.Exists(legacyManifest));
        Install(store, "model-a", "3", [Pin("model.bin", 'c')]);
        Assert.False(Directory.Exists(legacyDirectory));
        Assert.False(System.IO.File.Exists(legacyManifest));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a retention of zero keeps only the active bundle.
    /// </summary>
    [Fact]
    public void SpeechModelStore_PruneBundles_RetentionZero_KeepsOnlyActive()
    {
        // Arrange
        var store = new SpeechModelStore(
            new SpeechModelStoreOptions { RootPathOverride = _testRoot }, TimeSpan.FromSeconds(5), retainedPreviousBundles: 0);
        Install(store, "model-a", "1", [Pin("model.bin", 'a')]);

        // Act
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);

        // Assert
        Assert.Equal([second], BundleFolders(store, "model-a"));
    }

    /// <summary>
    ///     Proves that a superseded bundle with a file still open elsewhere is skipped whole - left intact and still
    ///     complete - rather than half deleted, and removed by a later cleanup once the handle is released. The probe
    ///     uses an exclusive open, which both Windows sharing and .NET's Unix file locking report.
    /// </summary>
    [Fact]
    public void SpeechModelStore_PruneBundles_FileInUse_SkipsCandidateThenDeletesAfterRelease()
    {
        // Arrange: three generations installed, with the oldest bundle's file held open (as a loaded model would be)
        var store = NewStore();
        var oldest = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        var oldestDirectory = Path.Join(store.GetModelDirectory("model-a"), "bundles", oldest);
        var held = new FileStream(Path.Join(oldestDirectory, "payload.bin"), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            // Act: the third install tries to prune the oldest bundle
            Install(store, "model-a", "3", [Pin("model.bin", 'c')]);

            // Assert: skipped whole - every file and its completeness marker are still there
            Assert.True(System.IO.File.Exists(Path.Join(oldestDirectory, "payload.bin")));
            Assert.True(System.IO.File.Exists(Path.Join(oldestDirectory, ".bundle-manifest.json")));
        }
        finally
        {
            held.Dispose();
        }

        // Act: once released, the next cleanup removes it
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.False(Directory.Exists(oldestDirectory));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a marker-less bundle folder (the remains of a partly deleted bundle) is garbage that a cleanup
    ///     removes, and that it never reads as a complete bundle in the meantime.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_BundleFolderWithoutMarker_IsRemoved()
    {
        // Arrange
        var store = NewStore();
        Install(store, "model-a", "1");
        var garbage = Path.Join(store.GetModelDirectory("model-a"), "bundles", "partly-deleted");
        Directory.CreateDirectory(garbage);
        System.IO.File.WriteAllText(Path.Join(garbage, "stale.bin"), "stale");

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.False(Directory.Exists(garbage));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that an inactive committed bundle that is neither active nor previous is not pruned by an install
    ///     step before it is activated: nothing is pruned for a model that is not installed.
    /// </summary>
    [Fact]
    public void SpeechModelStore_PruneBundles_NotInstalled_LeavesCommittedBundle()
    {
        // Arrange
        var store = NewStore();
        var files = new[] { Pin("model.bin", 'a') };
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "hello");
        var folder = SpeechModelStore.GetBundleFolderName(files);
        store.CommitBundle("model-a", operationId, staging, folder, files, 5);

        // Act
        store.PruneBundles("model-a");

        // Assert
        Assert.Equal(SpeechModelStore.BundleSlotState.MatchesPins, store.InspectBundle("model-a", folder, files));
    }

    /// <summary>
    ///     Proves that uninstalling removes every bundle (including the retained previous one), a legacy install, the
    ///     pointer and the manifests, so the model reads as not installed and a fresh install starts clean.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_RemovesAllBundlesLegacyAndPointer()
    {
        // Arrange: a legacy install upgraded once (so legacy is previous), then upgraded again keeps legacy and one bundle
        var store = NewStore();
        InstallLegacy(store, "model-a");
        Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        var modelDirectory = store.GetModelDirectory("model-a");

        // Act
        store.Uninstall("model-a");

        // Assert
        Assert.False(store.IsInstalled("model-a"));
        Assert.False(Directory.Exists(Path.Join(modelDirectory, "bundles")));
        Assert.False(Directory.Exists(Path.Join(modelDirectory, "current")));
        Assert.False(System.IO.File.Exists(Path.Join(modelDirectory, "active-bundle.json")));
        Assert.False(System.IO.File.Exists(Path.Join(modelDirectory, "install-manifest.json")));
    }

    /// <summary>
    ///     Proves that when a bundle folder cannot be deleted because a file in it is in use, the uninstall reports the
    ///     failure yet the model already reads as not installed (pointer and manifests are removed first), and repeating
    ///     the uninstall once the handle is released finishes the job.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_BundleFileInUse_ReadsNotInstalledAndRepeatFinishes()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Exclusive-delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange
        var store = NewStore();
        var folder = Install(store, "model-a", "1");
        var held = new FileStream(
            Path.Join(store.GetModelDirectory("model-a"), "bundles", folder, "payload.bin"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);

        try
        {
            // Act & Assert
            Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));
            Assert.False(store.IsInstalled("model-a"));
        }
        finally
        {
            held.Dispose();
        }

        store.Uninstall("model-a");
        Assert.False(Directory.Exists(Path.Join(store.GetModelDirectory("model-a"), "bundles", folder)));
    }

    /// <summary>
    ///     Proves that with a side-by-side install (an active bundle and a retained previous one), a file in use in either
    ///     bundle makes the uninstall report the failure while the model reads as not installed: no remaining bundle
    ///     (in particular the older one) is resolved as a surprise fallback, and repeating the uninstall once the handle is
    ///     released finishes the job.
    /// </summary>
    /// <param name="holdActive">Whether the open file is in the active bundle (otherwise in the previous one).</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpeechModelStore_Uninstall_SideBySideBundleFileInUse_ReadsNotInstalledAndRepeatFinishes(bool holdActive)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Exclusive-delete blocking semantics are only reliably reproducible on Windows.");
        }

        // Arrange: two bundles side by side, one file of the chosen bundle held open
        var store = NewStore();
        var previous = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var active = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        var held = new FileStream(
            Path.Join(store.GetModelDirectory("model-a"), "bundles", holdActive ? active : previous, "payload.bin"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);

        try
        {
            // Act & Assert
            Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));
            Assert.False(store.IsInstalled("model-a"));
            Assert.Null(store.ResolveActive("model-a"));
        }
        finally
        {
            held.Dispose();
        }

        store.Uninstall("model-a");
        Assert.Empty(BundleFolders(store, "model-a"));
    }

    /// <summary>
    ///     Proves that when the previous bundle's manifest cannot be deleted, the uninstall fails before it removes
    ///     anything that outranks it: the model still resolves to the very same active install (never a surprise older
    ///     one), and repeating the uninstall once the obstacle is gone removes everything.
    /// </summary>
    /// <remarks>
    ///     The obstacle is a read-only manifest file on Windows and a read-only bundle folder elsewhere; neither blocks
    ///     a privileged process on Unix, so the test is skipped there.
    /// </remarks>
    [Fact]
    public void SpeechModelStore_Uninstall_PreviousBundleMarkerLocked_KeepsActiveInstallResolvable()
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            Assert.Skip("A privileged process can delete from a read-only folder.");
        }

        // Arrange: two bundles side by side, the previous one made undeletable
        var store = NewStore();
        var previous = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        var activeDirectory = store.GetCurrentDirectory("model-a");
        var previousDirectory = Path.Join(store.GetModelDirectory("model-a"), "bundles", previous);
        var manifestPath = Path.Join(previousDirectory, ".bundle-manifest.json");
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(manifestPath, FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(previousDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        try
        {
            // Act & Assert: the failure leaves the same active install, intact
            Assert.Throws<SpeechModelStoreException>(() => store.Uninstall("model-a"));
            Assert.True(store.IsInstalled("model-a"));
            Assert.Equal(activeDirectory, store.GetCurrentDirectory("model-a"));
            Assert.True(File.Exists(Path.Join(activeDirectory, "payload.bin")));
        }
        finally
        {
            // Restore write access so the scratch directory can be cleaned up and the repeat can finish
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(manifestPath, FileAttributes.Normal);
            }
            else
            {
                File.SetUnixFileMode(previousDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        store.Uninstall("model-a");
        Assert.False(store.IsInstalled("model-a"));
        Assert.Empty(BundleFolders(store, "model-a"));
    }

    /// <summary>
    ///     Proves the bundle folder naming rule: a single bundle zip names its folder, several bundle zips give a
    ///     short order-independent hash, and a descriptor with no bundle zip gives a hash of its pins; a variant is
    ///     appended.
    /// </summary>
    [Fact]
    public void SpeechModelStore_GetBundleFolderName_BundlesNonBundlesAndVariants_FollowTheNamingRule()
    {
        // Arrange
        var one = new[] { Pin("kokoro-en-v1.0-int8-b2.zip", 'a') };
        var two = new[] { Pin("a-model-fp16-b1.zip", 'a'), Pin("b-model-int8-b3.zip", 'b') };
        var twoReordered = new[] { two[1], two[0] };
        var plain = new[] { Pin("model.bin", 'a'), Pin("tokens/vocab.txt", 'b') };
        var plainChanged = new[] { Pin("model.bin", 'a'), Pin("tokens/vocab.txt", 'c') };

        // Act & Assert
        Assert.Equal("kokoro-en-v1.0-int8-b2", SpeechModelStore.GetBundleFolderName(one));
        Assert.Equal("kokoro-en-v1.0-int8-b2-emotions", SpeechModelStore.GetBundleFolderName(one, "emotions"));
        var set = SpeechModelStore.GetBundleFolderName(two);
        Assert.Matches("^set-[0-9a-f]{16}$", set);
        Assert.Equal(set, SpeechModelStore.GetBundleFolderName(twoReordered));
        var files = SpeechModelStore.GetBundleFolderName(plain);
        Assert.Matches("^files-[0-9a-f]{16}$", files);
        Assert.NotEqual(files, SpeechModelStore.GetBundleFolderName(plainChanged));
        Assert.Equal(files + "-emotions", SpeechModelStore.GetBundleFolderName(plain, "emotions"));
        Assert.Throws<ArgumentException>(() => SpeechModelStore.GetBundleFolderName(plain, "a/b"));
        Assert.Throws<ArgumentNullException>(() => SpeechModelStore.GetBundleFolderName(null!));
    }

    /// <summary>
    ///     Proves that a writer waits a bounded time for another store instance's lock and then fails with a clear
    ///     error, while readers need no lock at all.
    /// </summary>
    [Fact]
    public void SpeechModelStore_Uninstall_LockHeldByOtherStore_ThrowsClearErrorWhileReadersStillWork()
    {
        // Arrange: one store holds the model's writer lock; a second store over the same root has a short wait
        var holder = NewStore();
        Install(holder, "model-a", "1");
        var contender = new SpeechModelStore(
            new SpeechModelStoreOptions { RootPathOverride = _testRoot }, TimeSpan.FromMilliseconds(100));
        using var lease = holder.AcquireLock("model-a", TestContext.Current.CancellationToken);

        // Act
        var exception = Assert.Throws<SpeechModelStoreException>(() => contender.Uninstall("model-a"));

        // Assert: a clear message, nothing removed, and the readers ignore the lock
        Assert.Contains("model-a", exception.Message);
        Assert.Contains("another process", exception.Message);
        Assert.True(contender.IsInstalled("model-a"));
        Assert.True(Directory.Exists(contender.GetCurrentDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that cleanup never waits for, or deletes behind the back of, another writer: while another store
    ///     instance holds the lock the pass is skipped (an abandoned-looking staging directory may be that writer's
    ///     live one), and it runs normally once the lock is released.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_LockHeldByOtherStore_SkipsThenRunsAfterRelease()
    {
        // Arrange
        var holder = NewStore();
        var contender = NewStore();
        var (_, staging) = BeginStagingWithFile(holder, "model-a", "payload.bin", "live");
        var lease = holder.AcquireLock("model-a", TestContext.Current.CancellationToken);
        try
        {
            // Act
            contender.CleanUpLeftovers("model-a");

            // Assert
            Assert.True(Directory.Exists(staging));
        }
        finally
        {
            lease.Dispose();
        }

        contender.CleanUpLeftovers("model-a");
        Assert.False(Directory.Exists(staging));
    }

    // ----- clean: previous bundle, stale pointer temporaries, robust pointer reads, pin clearing -----

    /// <summary>
    ///     Proves that a cleanup that includes the previous bundle removes it (and every older one) and leaves only the
    ///     active bundle, that the plain cleanup still keeps the previous one, and that the rollback target is gone.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_IncludePrevious_RemovesPreviousKeepsActive()
    {
        // Arrange: two generations, so the first is the previous bundle
        var store = NewStore();
        var first = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);

        // Act: the plain cleanup keeps the previous bundle, the cleanup with the option removes it
        store.CleanUpLeftovers("model-a");
        var keptByPlainCleanup = BundleFolders(store, "model-a");
        store.CleanUpLeftovers("model-a", includePrevious: true);

        // Assert
        Assert.Equal(new[] { first, second }.Order(StringComparer.Ordinal), keptByPlainCleanup);
        Assert.Equal([second], BundleFolders(store, "model-a"));
        var active = store.ResolveActive("model-a")!;
        Assert.Equal("bundles/" + second, active.Location);
        Assert.Null(active.PreviousLocation);
        Assert.Equal("2", System.IO.File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Throws<SpeechModelStoreException>(() => store.RollBack("model-a"));
    }

    /// <summary>
    ///     Proves that the awaitable form of the cleanup that includes the previous bundle removes it too.
    /// </summary>
    [Fact]
    public async Task SpeechModelStore_CleanUpLeftoversAsync_IncludePrevious_RemovesPreviousKeepsActive()
    {
        // Arrange
        var store = NewStore();
        Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);

        // Act
        await store.CleanUpLeftoversAsync("model-a", includePrevious: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([second], BundleFolders(store, "model-a"));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a legacy 0.3.x <c>current/</c> that is the previous bundle is removed (with its manifest) by the
    ///     cleanup that includes the previous bundle, while a legacy install that is the <em>active</em> bundle is never
    ///     removed.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_IncludePrevious_LegacyIsTreatedLikeAnyOtherBundle()
    {
        // Arrange: a legacy install that is still the active bundle, and one that was upgraded (so it is the previous)
        var store = NewStore();
        InstallLegacy(store, "legacy-active");
        InstallLegacy(store, "legacy-previous");
        Install(store, "legacy-previous", "2", [Pin("model.bin", 'b')]);

        // Act
        store.CleanUpLeftovers("legacy-active", includePrevious: true);
        store.CleanUpLeftovers("legacy-previous", includePrevious: true);

        // Assert
        Assert.True(store.IsInstalled("legacy-active"));
        Assert.True(Directory.Exists(store.GetLegacyCurrentDirectory("legacy-active")));
        Assert.True(store.IsInstalled("legacy-previous"));
        Assert.False(Directory.Exists(store.GetLegacyCurrentDirectory("legacy-previous")));
        Assert.False(System.IO.File.Exists(Path.Join(store.GetModelDirectory("legacy-previous"), "install-manifest.json")));
    }

    /// <summary>
    ///     Proves that a previous bundle with a file in use is skipped whole by the cleanup that includes it, and
    ///     removed by a later one once the handle is released; the active bundle is never touched.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_IncludePrevious_PreviousInUse_SkipsThenRemovesAfterRelease()
    {
        // Arrange: the previous bundle's file is held open, as a loaded model would hold it
        var store = NewStore();
        var first = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        var firstDirectory = Path.Join(store.GetModelDirectory("model-a"), "bundles", first);
        var held = new FileStream(Path.Join(firstDirectory, "payload.bin"), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            // Act
            store.CleanUpLeftovers("model-a", includePrevious: true);

            // Assert: skipped whole, still complete and still the rollback target
            Assert.True(System.IO.File.Exists(Path.Join(firstDirectory, ".bundle-manifest.json")));
            Assert.Equal("bundles/" + first, store.ResolveActive("model-a")!.PreviousLocation);
        }
        finally
        {
            held.Dispose();
        }

        // Act: once released, the next cleanup removes it
        store.CleanUpLeftovers("model-a", includePrevious: true);

        // Assert
        Assert.Equal([second], BundleFolders(store, "model-a"));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Documents that a bundle committed but never activated (a crash between its commit and its pointer flip) is
    ///     removed by a cleanup while another bundle is active; the next install simply downloads it again.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_CommittedButNeverActivatedBundle_IsRemovedWhileAnotherIsActive()
    {
        // Arrange: bundle A active, bundle B committed but never activated
        var store = NewStore();
        Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var files = new[] { Pin("model.bin", 'b') };
        var (operationId, staging) = BeginStagingWithFile(store, "model-a", "payload.bin", "2");
        var folder = SpeechModelStore.GetBundleFolderName(files);
        store.CommitBundle("model-a", operationId, staging, folder, files, 1);
        Assert.Equal(SpeechModelStore.BundleSlotState.MatchesPins, store.InspectBundle("model-a", folder, files));

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        Assert.Equal(SpeechModelStore.BundleSlotState.Absent, store.InspectBundle("model-a", folder, files));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a stray pointer temporary file of a crashed flip is removed by the next pointer write.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ActivateBundle_LeftoverPointerTemporary_IsRemovedByNextFlip()
    {
        // Arrange
        var store = NewStore();
        var folderA = Install(store, "model-a", "A");
        Install(store, "model-a", "B");
        var leftover = Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json.tmp-0123456789abcdef");
        System.IO.File.WriteAllText(leftover, "{ half written");

        // Act
        store.ActivateBundle("model-a", folderA);

        // Assert
        Assert.False(System.IO.File.Exists(leftover));
        Assert.Equal("bundles/" + folderA, store.ResolveActive("model-a")!.Location);
    }

    /// <summary>
    ///     Proves that a cleanup removes a stray pointer temporary file, but never while another writer holds the lock
    ///     (the file could then be that writer's live temporary).
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_LeftoverPointerTemporary_IsRemovedOnlyUnderTheLock()
    {
        // Arrange
        var holder = NewStore();
        var contender = NewStore();
        Install(holder, "model-a", "A");
        var leftover = Path.Join(holder.GetModelDirectory("model-a"), "active-bundle.json.tmp-fedcba9876543210");
        System.IO.File.WriteAllText(leftover, "{ half written");
        var lease = holder.AcquireLock("model-a", TestContext.Current.CancellationToken);
        try
        {
            // Act & Assert: skipped while another writer holds the lock
            contender.CleanUpLeftovers("model-a");
            Assert.True(System.IO.File.Exists(leftover));
        }
        finally
        {
            lease.Dispose();
        }

        // Act & Assert: removed once the lock is free, and the pointer is untouched
        contender.CleanUpLeftovers("model-a");
        Assert.False(System.IO.File.Exists(leftover));
        Assert.True(contender.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that activating the bundle that is already active still clears a pin (keeping the previous bundle),
    ///     and writes nothing at all when there is no pin to clear.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ActivateBundle_AlreadyActive_ClearsPinAndOtherwiseWritesNothing()
    {
        // Arrange: roll back to the first bundle, which pins it
        var store = NewStore();
        var first = Install(store, "model-a", "1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "2", [Pin("model.bin", 'b')]);
        store.RollBack("model-a");
        Assert.True(store.ResolveActive("model-a")!.Pinned);
        var pointerPath = Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json");

        // Act: activate the already-active bundle
        store.ActivateBundle("model-a", first);

        // Assert: still active, unpinned again, previous kept
        var active = store.ResolveActive("model-a")!;
        Assert.Equal("bundles/" + first, active.Location);
        Assert.False(active.Pinned);
        Assert.Equal("bundles/" + second, active.PreviousLocation);
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("model.bin", 'c')])));

        // Act: activate it again, now that there is no pin
        var pointerBefore = System.IO.File.ReadAllBytes(pointerPath);
        store.ActivateBundle("model-a", first);

        // Assert: nothing was rewritten
        Assert.Equal(pointerBefore, System.IO.File.ReadAllBytes(pointerPath));
    }

    /// <summary>
    ///     Proves that a pointer that is locked for a moment (a writer's replace, a scanner) is read after a short
    ///     bounded retry instead of being mistaken for absent.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerTransientlyLocked_ReadsPointerAfterRetry()
    {
        // Arrange: a bundle behind a pointer, the pointer held exclusively until the second wait
        var writer = NewStore();
        var folder = Install(writer, "model-a", "A");
        var pointerPath = Path.Join(writer.GetModelDirectory("model-a"), "active-bundle.json");
        var held = new FileStream(pointerPath, FileMode.Open, FileAccess.Read, FileShare.None);
        var sleeps = 0;
        var reader = NewStoreWithPointerRetries(
            Enumerable.Repeat(TimeSpan.Zero, 6).ToArray(),
            _ =>
            {
                if (++sleeps == 2)
                {
                    held.Dispose();
                }
            });
        try
        {
            // Act
            var active = reader.ResolveActive("model-a");

            // Assert
            Assert.NotNull(active);
            Assert.Equal("bundles/" + folder, active.Location);
            Assert.Equal(2, sleeps);
        }
        finally
        {
            held.Dispose();
        }
    }

    /// <summary>
    ///     Proves that a pointer that is present but stays locked is never treated as absent: even with an older
    ///     legacy install to fall back to, readers get a clear <see cref="SpeechModelStoreException"/> after the
    ///     retries, and the best-effort cleanup neither throws nor prunes anything.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerPersistentlyLocked_ThrowsClearExceptionAndIsNeverAbsent()
    {
        // Arrange: a legacy install upgraded once, so a pointer exists and a stale fallback (the legacy folder) too
        var writer = NewStore();
        InstallLegacy(writer, "model-a");
        var folder = Install(writer, "model-a", "2", [Pin("model.bin", 'b')]);
        var garbage = Path.Join(writer.GetModelDirectory("model-a"), "bundles", "unused");
        Directory.CreateDirectory(garbage);
        var pointerPath = Path.Join(writer.GetModelDirectory("model-a"), "active-bundle.json");
        var sleeps = 0;
        var reader = NewStoreWithPointerRetries(Enumerable.Repeat(TimeSpan.Zero, 4).ToArray(), _ => sleeps++);
        using (new FileStream(pointerPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // Act
            var exception = Assert.Throws<SpeechModelStoreException>(() => reader.IsInstalled("model-a"));
            var currentException = Record.Exception(() => reader.GetCurrentDirectory("model-a"));
            var cleanupException = Record.Exception(() => reader.CleanUpLeftovers("model-a"));

            // Assert: a clear message that names the pointer, the cause preserved, the retries used up, nothing pruned
            Assert.Contains("active-bundle.json", exception.Message);
            Assert.NotNull(exception.InnerException);
            Assert.IsType<SpeechModelStoreException>(currentException);
            Assert.Null(cleanupException);
            Assert.True(Directory.Exists(garbage));
            Assert.True(sleeps >= 4);
        }

        // Assert: once the lock is gone the pointer, not the legacy install, is used
        Assert.Equal(Path.Join(writer.GetModelDirectory("model-a"), "bundles", folder), reader.GetCurrentDirectory("model-a"));
    }

    /// <summary>
    ///     Proves that a pointer that is genuinely absent reads as absent after exactly one confirming wait (the legacy
    ///     install is used), and at once - without any wait - when the model has no folder at all.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerGenuinelyAbsent_IsAbsentAfterOneConfirmingWait()
    {
        // Arrange
        var sleeps = 0;
        var store = NewStoreWithPointerRetries(Enumerable.Repeat(TimeSpan.Zero, 8).ToArray(), _ => sleeps++);
        InstallLegacy(store, "legacy");

        // Act
        var legacyActive = store.ResolveActive("legacy");
        var legacySleeps = sleeps;
        var missingActive = store.ResolveActive("never-installed");

        // Assert
        Assert.Equal("current", legacyActive!.Location);
        Assert.Equal(1, legacySleeps);
        Assert.Null(missingActive);
        Assert.Equal(1, sleeps);
    }

    /// <summary>
    ///     Proves that a pointer that is momentarily not found (the gap of a replace) but is back at the confirming look
    ///     is read rather than treated as absent.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerNotFoundThenAppears_ReadsPointer()
    {
        // Arrange: a bundle behind a pointer, the pointer file removed and put back by the first wait
        var writer = NewStore();
        var folder = Install(writer, "model-a", "A");
        var pointerPath = Path.Join(writer.GetModelDirectory("model-a"), "active-bundle.json");
        var pointerText = System.IO.File.ReadAllText(pointerPath);
        System.IO.File.Delete(pointerPath);
        var reader = NewStoreWithPointerRetries(
            [TimeSpan.Zero, TimeSpan.Zero],
            _ => System.IO.File.WriteAllText(pointerPath, pointerText));

        // Act
        var active = reader.ResolveActive("model-a");

        // Assert
        Assert.NotNull(active);
        Assert.Equal("bundles/" + folder, active.Location);
    }

    /// <summary>
    ///     Proves that when the pointer names a bundle that is missing (its folder rename was not persisted by a power
    ///     loss) or incomplete (its manifest is missing), the model resolves to the complete previous bundle for every
    ///     query, and that the readers write nothing.
    /// </summary>
    /// <param name="keepFolder"><see langword="true"/> to leave the folder without its manifest instead of removing it.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpeechModelStore_ResolveActive_PointerNamesMissingOrIncompleteBundle_FallsBackToPrevious(bool keepFolder)
    {
        // Arrange: two generations, then the newest bundle lost as a power loss can leave it
        var store = NewStore();
        var oldPins = new[] { Pin("alpha-model-int8-b1.zip", 'a') };
        var newPins = new[] { Pin("alpha-model-int8-b2.zip", 'b') };
        var older = Install(store, "model-a", "version-1", oldPins);
        var newer = Install(store, "model-a", "version-2", newPins);
        var newerDirectory = Path.Join(store.GetModelDirectory("model-a"), "bundles", newer);
        if (keepFolder)
        {
            File.Delete(Path.Join(newerDirectory, ".bundle-manifest.json"));
        }
        else
        {
            Directory.Delete(newerDirectory, recursive: true);
        }

        var pointerPath = Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json");
        var pointerBefore = File.ReadAllText(pointerPath);

        // Act
        var resolved = store.ResolveActive("model-a");

        // Assert: every query agrees on the previous bundle and nothing was written
        Assert.NotNull(resolved);
        Assert.Equal("bundles/" + older, resolved.Location);
        Assert.True(resolved.NeedsRepair);
        Assert.False(resolved.Pinned);
        Assert.Null(resolved.PreviousLocation);
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal(Path.Join(store.GetModelDirectory("model-a"), "bundles", older), store.GetCurrentDirectory("model-a"));
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
        Assert.Equal(["alpha-model-int8-b1"], store.GetInstalledBundleNames("model-a"));
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor(oldPins)));
        Assert.True(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor(newPins)));
        Assert.Equal(pointerBefore, File.ReadAllText(pointerPath));
    }

    /// <summary>
    ///     Proves that when the pointer's active and previous bundles are both unusable, a complete legacy install is
    ///     used in place (ahead of any newer complete bundle) and nothing is written.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_PointerBundlesUnusable_FallsBackToLegacyAheadOfNewestBundle()
    {
        // Arrange
        var store = NewStore();
        InstallLegacy(store, "model-a");
        WriteBundle(store, "model-a", "newer", ValidManifestJson("2027-01-01T00:00:00Z"));
        WritePointerFile(store, "model-a", "bundles/gone", "bundles/also-gone");
        var snapshot = Snapshot(store.GetModelDirectory("model-a"));

        // Act
        var resolved = store.ResolveActive("model-a");

        // Assert
        Assert.NotNull(resolved);
        Assert.Equal("current", resolved.Location);
        Assert.Equal(store.GetLegacyCurrentDirectory("model-a"), store.GetCurrentDirectory("model-a"));
        Assert.True(store.IsInstalled("model-a"));
        Assert.Equal(snapshot, Snapshot(store.GetModelDirectory("model-a")));
    }

    /// <summary>
    ///     Proves that with no usable pointer, previous bundle or legacy install, the newest complete bundle (latest
    ///     manifest install time, lowest folder name among equal times) is used, and a newer bundle with a malformed
    ///     manifest is skipped.
    /// </summary>
    /// <param name="pointerNamesMissingBundle">
    ///     <see langword="true"/> for a pointer naming a missing bundle; <see langword="false"/> for no pointer at all.
    /// </param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpeechModelStore_ResolveActive_NoPointerPreviousOrLegacy_UsesNewestCompleteBundle(bool pointerNamesMissingBundle)
    {
        // Arrange: an old bundle, two bundles of equal newest time, and a still newer bundle with a bad manifest
        var store = NewStore();
        WriteBundle(store, "model-a", "old", ValidManifestJson("2026-01-01T00:00:00Z"));
        WriteBundle(store, "model-a", "tie-b", ValidManifestJson("2026-03-01T00:00:00Z"));
        WriteBundle(store, "model-a", "tie-a", ValidManifestJson("2026-03-01T00:00:00Z"));
        WriteBundle(store, "model-a", "broken", ValidManifestJson("2027-01-01T00:00:00Z").Replace("\"schemaVersion\":1", "\"schemaVersion\":9"));
        if (pointerNamesMissingBundle)
        {
            WritePointerFile(store, "model-a", "bundles/gone", null);
        }

        // Act
        var resolved = store.ResolveActive("model-a");

        // Assert
        Assert.NotNull(resolved);
        Assert.Equal("bundles/tie-a", resolved.Location);
        Assert.True(resolved.NeedsRepair);
        Assert.Equal(Path.Join(store.GetModelDirectory("model-a"), "bundles", "tie-a"), store.GetCurrentDirectory("model-a"));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a model is reported as not installed only when no bundle at all is complete: the pointer names a
    ///     missing bundle, the previous bundle has no manifest and the only other bundle has a malformed one.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ResolveActive_NoCompleteBundleAnywhere_ReadsAsNotInstalled()
    {
        // Arrange
        var store = NewStore();
        var half = Path.Join(store.GetModelDirectory("model-a"), "bundles", "half");
        Directory.CreateDirectory(half);
        File.WriteAllText(Path.Join(half, "payload.bin"), "half");
        WriteBundle(store, "model-a", "malformed", "not json");
        WritePointerFile(store, "model-a", "bundles/gone", "bundles/half");

        // Act & Assert
        Assert.Null(store.ResolveActive("model-a"));
        Assert.False(store.IsInstalled("model-a"));
        Assert.Equal(store.GetLegacyCurrentDirectory("model-a"), store.GetCurrentDirectory("model-a"));
        Assert.False(store.IsOutdated("model-a", new SpeechModelDownloadDescriptor([Pin("model.bin", 'a')])));
        Assert.Empty(store.GetInstalledBundleNames("model-a"));
    }

    /// <summary>
    ///     Proves that retention keeps the bundle the resolution fell back to (without a repair) and prunes the others.
    /// </summary>
    [Fact]
    public void SpeechModelStore_PruneBundles_FallbackBundle_IsKeptAndOthersPruned()
    {
        // Arrange: the pointer names a missing bundle; two complete bundles exist, the newer one is the fallback
        var store = NewStore();
        WriteBundle(store, "model-a", "older", ValidManifestJson("2026-01-01T00:00:00Z"));
        var newer = WriteBundle(store, "model-a", "newer", ValidManifestJson("2026-02-01T00:00:00Z"));
        WritePointerFile(store, "model-a", "bundles/gone", null);

        // Act
        store.PruneBundles("model-a");

        // Assert
        Assert.Equal(["newer"], BundleFolders(store, "model-a"));
        Assert.Equal(newer, store.GetCurrentDirectory("model-a"));
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>
    ///     Proves that a cleanup repairs the pointer under the lock so it names the resolved bundle (unpinned, with no
    ///     previous), prunes everything else and leaves the resolution unchanged.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_PointerNamesMissingBundle_RepairsPointerToResolvedBundle()
    {
        // Arrange: generations A and B, B lost, and an unrelated complete bundle C
        var store = NewStore();
        var older = Install(store, "model-a", "version-1", [Pin("model.bin", 'a')]);
        var newer = Install(store, "model-a", "version-2", [Pin("model.bin", 'b')]);
        Directory.Delete(Path.Join(store.GetModelDirectory("model-a"), "bundles", newer), recursive: true);
        WriteBundle(store, "model-a", "stray", ValidManifestJson("2030-01-01T00:00:00Z"));
        Assert.True(store.ResolveActive("model-a")!.NeedsRepair);

        // Act
        store.CleanUpLeftovers("model-a");

        // Assert
        var (active, previous, pinned) = ReadPointerFile(store, "model-a");
        Assert.Equal("bundles/" + older, active);
        Assert.Null(previous);
        Assert.False(pinned);
        Assert.Equal([older], BundleFolders(store, "model-a"));
        var resolved = store.ResolveActive("model-a");
        Assert.NotNull(resolved);
        Assert.Equal("bundles/" + older, resolved.Location);
        Assert.False(resolved.NeedsRepair);
        Assert.Equal("version-1", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that a cleanup never rewrites a healthy pointer, so a pin is preserved, and that a pin names one
    ///     bundle: when the pinned bundle is lost the fallback is not pinned.
    /// </summary>
    [Fact]
    public void SpeechModelStore_CleanUpLeftovers_PinnedPointer_PinKeptWhileBundleCompleteAndNotCarriedToFallback()
    {
        // Arrange: a rolled-back (pinned) pointer
        var store = NewStore();
        Install(store, "model-a", "version-1", [Pin("model.bin", 'a')]);
        var second = Install(store, "model-a", "version-2", [Pin("model.bin", 'b')]);
        var rolledBackTo = store.RollBack("model-a");
        var pointerPath = Path.Join(store.GetModelDirectory("model-a"), "active-bundle.json");
        var pointerBefore = File.ReadAllText(pointerPath);
        var newest = new SpeechModelDownloadDescriptor([Pin("model.bin", 'c')]);

        // Act & Assert: a healthy pinned pointer is left byte-identical
        store.CleanUpLeftovers("model-a");
        Assert.Equal(pointerBefore, File.ReadAllText(pointerPath));
        Assert.True(store.ResolveActive("model-a")!.Pinned);
        Assert.False(store.IsOutdated("model-a", newest));

        // Act & Assert: the pinned bundle is lost, so the (unpinned) previous bundle is used and the pointer repaired to it
        Directory.Delete(Path.Join(store.GetModelDirectory("model-a"), "bundles", rolledBackTo), recursive: true);
        var fallback = store.ResolveActive("model-a");
        Assert.NotNull(fallback);
        Assert.Equal("bundles/" + second, fallback.Location);
        Assert.False(fallback.Pinned);
        Assert.True(store.IsOutdated("model-a", newest));
        store.CleanUpLeftovers("model-a");
        var (active, _, pinned) = ReadPointerFile(store, "model-a");
        Assert.Equal("bundles/" + second, active);
        Assert.False(pinned);
    }

    /// <summary>
    ///     Proves that activating the bundle the resolution fell back to rewrites the pointer to name it, that the next
    ///     install records it as the previous bundle, and that a rollback has no previous bundle while the pointer is
    ///     stale.
    /// </summary>
    [Fact]
    public void SpeechModelStore_ActivateBundle_FallbackBundle_RewritesPointerAndBecomesPrevious()
    {
        // Arrange
        var store = NewStore();
        var older = Install(store, "model-a", "version-1", [Pin("model.bin", 'a')]);
        var newer = Install(store, "model-a", "version-2", [Pin("model.bin", 'b')]);
        Directory.Delete(Path.Join(store.GetModelDirectory("model-a"), "bundles", newer), recursive: true);
        var rollBack = Record.Exception(() => store.RollBack("model-a"));

        // Act
        store.ActivateBundle("model-a", older);
        var third = Install(store, "model-a", "version-3", [Pin("model.bin", 'c')]);

        // Assert
        Assert.IsType<SpeechModelStoreException>(rollBack);
        var (active, previous, pinned) = ReadPointerFile(store, "model-a");
        Assert.Equal("bundles/" + third, active);
        Assert.Equal("bundles/" + older, previous);
        Assert.False(pinned);
        Assert.Equal("version-3", File.ReadAllText(Path.Join(store.GetCurrentDirectory("model-a"), "payload.bin")));
    }

    /// <summary>
    ///     Proves that a bundle manifest that is malformed (no or wrong schema version, missing or null required
    ///     members, a bad pin, a path escaping the bundle folder, a negative size, an inconsistent bundle name) does not
    ///     make a bundle complete: the model reads as not installed and the bundle is skipped by the fallback.
    /// </summary>
    /// <param name="manifestJson">The malformed manifest text.</param>
    [Theory]
    [MemberData(nameof(InvalidManifests))]
    public void SpeechModelStore_ResolveActive_MalformedBundleManifest_IsIncompleteAndSkipped(string manifestJson)
    {
        // Arrange: the same malformed (and newest) bundle alone, and beside an older valid one
        var store = NewStore();
        WriteBundle(store, "alone", "bad", manifestJson);
        WritePointerFile(store, "alone", "bundles/bad", null);
        WriteBundle(store, "beside", "bad", manifestJson);
        WriteBundle(store, "beside", "good", ValidManifestJson("2020-01-01T00:00:00Z"));
        WritePointerFile(store, "beside", "bundles/bad", null);

        // Act & Assert
        Assert.False(store.IsInstalled("alone"));
        Assert.Equal(
            SpeechModelStore.BundleSlotState.Incomplete,
            store.InspectBundle("alone", "bad", [Pin("model.bin", 'a')]));
        Assert.Equal("bundles/good", store.ResolveActive("beside")!.Location);
        Assert.Throws<SpeechModelStoreException>(() => store.ActivateBundle("alone", "bad"));
    }

    /// <summary>
    ///     Proves that well-formed manifests (with and without pins and bundle names, a nested path, an upper-case
    ///     checksum) are accepted as complete.
    /// </summary>
    /// <param name="manifestJson">The valid manifest text.</param>
    [Theory]
    [MemberData(nameof(ValidManifests))]
    public void SpeechModelStore_ResolveActive_ValidBundleManifest_IsAccepted(string manifestJson)
    {
        // Arrange
        var store = NewStore();
        WriteBundle(store, "model-a", "bundle", manifestJson);
        WritePointerFile(store, "model-a", "bundles/bundle", null);

        // Act
        var resolved = store.ResolveActive("model-a");

        // Assert
        Assert.NotNull(resolved);
        Assert.Equal("bundles/bundle", resolved.Location);
        Assert.False(resolved.NeedsRepair);
        Assert.True(store.IsInstalled("model-a"));
    }

    /// <summary>The manifests <see cref="SpeechModelStore_ResolveActive_MalformedBundleManifest_IsIncompleteAndSkipped"/> runs with.</summary>
    public static TheoryData<string> InvalidManifests()
    {
        var valid = ValidManifestJson("2026-06-01T00:00:00Z");
        var hash = new string('a', 64);
        return new TheoryData<string>
        {
            "not json",
            "[]",
            "null",
            "{}",
            valid.Replace("\"schemaVersion\":1,", string.Empty),
            valid.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"),
            valid.Replace("\"schemaVersion\":1", "\"schemaVersion\":0"),
            valid.Replace("\"bundles\":[],", string.Empty),
            valid.Replace("\"bundles\":[]", "\"bundles\":null"),
            valid.Replace("\"bundles\":[]", "\"bundles\":[null]"),
            valid.Replace("\"bundles\":[]", "\"bundles\":[\"no-such-zip\"]"),
            valid.Replace("\"files\":[{", "\"files\":[null,{"),
            valid.Replace("\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + hash + "\"}]", "\"files\":null"),
            valid.Replace("\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + hash + "\"}],", string.Empty),
            valid.Replace(hash, new string('a', 63)),
            valid.Replace(hash, new string('g', 64)),
            valid.Replace("\"sha256\":\"" + hash + "\"", "\"sha256\":null"),
            valid.Replace("\"path\":\"model.bin\"", "\"path\":null"),
            valid.Replace("\"path\":\"model.bin\"", "\"path\":\"\""),
            valid.Replace("model.bin", "../model.bin"),
            valid.Replace("model.bin", "a/../../model.bin"),
            valid.Replace("model.bin", "/etc/model.bin"),
            valid.Replace("model.bin", "a//model.bin"),
            valid.Replace("model.bin", "./model.bin"),
            valid.Replace("model.bin", "a\\\\model.bin"),
            valid.Replace("model.bin", "C:\\\\model.bin"),
            valid.Replace("\"totalSizeBytes\":5", "\"totalSizeBytes\":-1"),
            valid.Replace("2026-06-01T00:00:00Z", "0001-01-01T00:00:00Z"),
            valid.Replace(
                "\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + hash + "\"}]",
                "\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + hash + "\"},{\"path\":\"MODEL.bin\",\"sha256\":\"" + hash + "\"}]"),
        };
    }

    /// <summary>The manifests <see cref="SpeechModelStore_ResolveActive_ValidBundleManifest_IsAccepted"/> runs with.</summary>
    public static TheoryData<string> ValidManifests()
    {
        var valid = ValidManifestJson("2026-06-01T00:00:00Z");
        var hash = new string('a', 64);
        return new TheoryData<string>
        {
            valid,
            valid.Replace(hash, hash.ToUpperInvariant()),
            valid.Replace("\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + hash + "\"}]", "\"files\":[]"),
            valid.Replace("\"totalSizeBytes\":5", "\"totalSizeBytes\":0"),
            valid.Replace(
                "\"bundles\":[],\"files\":[{\"path\":\"model.bin\"",
                "\"bundles\":[\"alpha-model-int8-b1\"],\"files\":[{\"path\":\"alpha-model-int8-b1.zip\",\"sha256\":\"" + hash + "\"},{\"path\":\"sub/dir/model.bin\""),
        };
    }

    /// <summary>
    ///     Builds a well-formed bundle manifest with one pinned file.
    /// </summary>
    /// <param name="installedAt">The install time text.</param>
    private static string ValidManifestJson(string installedAt) =>
        "{\"schemaVersion\":1,\"bundles\":[],\"files\":[{\"path\":\"model.bin\",\"sha256\":\"" + new string('a', 64) +
        "\"}],\"totalSizeBytes\":5,\"installedAtUtc\":\"" + installedAt + "\"}";

    /// <summary>
    ///     Hand-writes a bundle folder with a payload and the given manifest text, as a crash or an older writer could leave it.
    /// </summary>
    /// <param name="store">The store whose root to build under.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="folder">The bundle folder name.</param>
    /// <param name="manifestJson">The manifest file text.</param>
    /// <returns>The absolute path of the bundle folder.</returns>
    private static string WriteBundle(SpeechModelStore store, string modelId, string folder, string manifestJson)
    {
        var directory = Path.Join(store.GetModelDirectory(modelId), "bundles", folder);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Join(directory, "payload.bin"), folder);
        File.WriteAllText(Path.Join(directory, ".bundle-manifest.json"), manifestJson);
        return directory;
    }

    /// <summary>
    ///     Hand-writes a pointer file.
    /// </summary>
    /// <param name="store">The store whose root to build under.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="active">The active location.</param>
    /// <param name="previous">The previous location, or <see langword="null"/>.</param>
    private static void WritePointerFile(SpeechModelStore store, string modelId, string active, string? previous)
    {
        Directory.CreateDirectory(store.GetModelDirectory(modelId));
        File.WriteAllText(
            Path.Join(store.GetModelDirectory(modelId), "active-bundle.json"),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                active,
                previous,
                pinned = false,
                updatedAtUtc = "2026-01-01T00:00:00Z",
            }));
    }

    /// <summary>
    ///     Reads the pointer file of a model.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="modelId">The model id.</param>
    private static (string? Active, string? Previous, bool Pinned) ReadPointerFile(SpeechModelStore store, string modelId)
    {
        using var document = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Join(store.GetModelDirectory(modelId), "active-bundle.json")));
        var root = document.RootElement;
        return (
            root.GetProperty("active").GetString(),
            root.GetProperty("previous").GetString(),
            root.GetProperty("pinned").GetBoolean());
    }

    /// <summary>
    ///     Writes a complete bundle through the store's install composition and returns its folder name.
    /// </summary>
    /// <param name="store">The store to install into.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="content">The text written to <c>payload.bin</c>.</param>
    /// <param name="files">The descriptor pins to record, or <see langword="null"/> for none.</param>
    private static string Install(
        SpeechModelStore store,
        string modelId,
        string content,
        IReadOnlyList<SpeechModelDownloadFile>? files = null)
    {
        var (operationId, staging) = BeginStagingWithFile(store, modelId, "payload.bin", content);
        return store.CompleteInstall(modelId, operationId, staging, content.Length, files);
    }

    /// <summary>
    ///     Hand-builds a legacy (0.3.x) install: <c>current/payload.bin</c> plus <c>install-manifest.json</c>.
    /// </summary>
    /// <param name="store">The store whose root to build under.</param>
    /// <param name="modelId">The model id.</param>
    /// <param name="bundleName">An optional bundle name to leave a <c>licenses/{name}/</c> metadata folder for.</param>
    /// <returns>The path of the legacy manifest file.</returns>
    private static string InstallLegacy(SpeechModelStore store, string modelId, string? bundleName = null)
    {
        var current = store.GetLegacyCurrentDirectory(modelId);
        Directory.CreateDirectory(current);
        System.IO.File.WriteAllText(Path.Join(current, "payload.bin"), "legacy");
        if (bundleName is not null)
        {
            var license = Path.Join(current, "licenses", bundleName);
            Directory.CreateDirectory(license);
            System.IO.File.WriteAllText(Path.Join(license, "LICENSE"), "license");
        }

        var manifestPath = Path.Join(store.GetModelDirectory(modelId), "install-manifest.json");
        System.IO.File.WriteAllText(manifestPath, """{"TotalSizeBytes":6,"InstalledAtUtc":"2026-01-01T00:00:00+00:00"}""");
        return manifestPath;
    }

    /// <summary>
    ///     Builds a descriptor file whose checksum is 64 copies of one hexadecimal digit.
    /// </summary>
    /// <param name="relativeInstallPath">The install path.</param>
    /// <param name="digit">The hexadecimal digit repeated to make the pinned checksum.</param>
    private static SpeechModelDownloadFile Pin(string relativeInstallPath, char digit) =>
        new(new Uri("https://example.test/" + Path.GetFileName(relativeInstallPath)), new string(digit, 64), relativeInstallPath);

    /// <summary>
    ///     Lists the bundle folder names of a model, sorted ordinally.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="modelId">The model id.</param>
    private static string[] BundleFolders(SpeechModelStore store, string modelId)
    {
        var bundles = Path.Join(store.GetModelDirectory(modelId), "bundles");
        return Directory.Exists(bundles)
            ? [.. Directory.EnumerateDirectories(bundles).Select(directory => Path.GetFileName(directory)).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    ///     Captures every file under a directory (relative path, length, last write time and SHA-256) so a test can
    ///     prove nothing was moved, rewritten or created.
    /// </summary>
    /// <param name="directory">The directory to capture.</param>
    private static string[] Snapshot(string directory) =>
        [.. Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(entry => Directory.Exists(entry)
                ? Path.GetRelativePath(directory, entry) + "/"
                : $"{Path.GetRelativePath(directory, entry)}|{new FileInfo(entry).Length}|{new FileInfo(entry).LastWriteTimeUtc.Ticks}|" +
                  Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(entry))))];

    /// <summary>
    ///     Writes a partial-download file into a model's partial directory and returns its path.
    /// </summary>
    private static string WritePartialFile(SpeechModelStore store, string modelId)
    {
        var partialDirectory = store.GetPartialDirectory(modelId);
        Directory.CreateDirectory(partialDirectory);
        var path = Path.Join(partialDirectory, new string('a', 64) + ".part");
        File.WriteAllText(path, "first bytes");
        return path;
    }

    /// <summary>
    ///     Constructs a store rooted at this test's scratch directory.
    /// </summary>
    private SpeechModelStore NewStore() =>
        new(new SpeechModelStoreOptions { RootPathOverride = _testRoot });

    /// <summary>
    ///     Constructs a store rooted at this test's scratch directory with injected pointer-read retry waits, so a test
    ///     runs the retries instantly and can act between the attempts.
    /// </summary>
    /// <param name="delays">The waits between the attempts.</param>
    /// <param name="sleep">Performs one wait.</param>
    private SpeechModelStore NewStoreWithPointerRetries(IReadOnlyList<TimeSpan> delays, Action<TimeSpan> sleep) =>
        new(
            new SpeechModelStoreOptions { RootPathOverride = _testRoot },
            TimeSpan.FromSeconds(5),
            pointerReadDelays: delays,
            pointerReadSleep: sleep);

    /// <summary>
    ///     Begins staging for a model and writes one text file into the staging directory,
    ///     returning the operation id and staging directory ready for
    ///     <see cref="SpeechModelStore.CompleteInstall"/>.
    /// </summary>
    private static (string OperationId, string StagingDirectory) BeginStagingWithFile(
        SpeechModelStore store,
        string modelId,
        string relativePath,
        string content)
    {
        var (operationId, stagingDirectory) = store.BeginStaging(modelId);
        File.WriteAllText(Path.Join(stagingDirectory, relativePath), content);
        return (operationId, stagingDirectory);
    }
}
