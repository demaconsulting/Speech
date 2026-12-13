### CleanCommand

**Purpose**: Implement `clean <modelId> [--previous]`: best-effort removal of the partial-install and staging
directories that an interrupted or failed download left behind for one model, of stray pointer temporary files, and of
unused bundles (every bundle that is neither the active nor the previous one, including a bundle that was committed
but never activated; a bundle a program still has open is skipped and removed by a later `clean`). With the optional
`--previous` flag it also removes the **previous** bundle (the rollback target; a legacy 0.3.x `current/` counts as
one), leaving only the active bundle, which is never removed. The flag is the only addition to the command's surface:
there is no rollback or pin command.

**Data Model**: None; the positional argument is the model id and `--previous` an optional flag (either order).

**Key Methods**:

- **RunAsync(context)**: Creates the catalog through `CliModelCatalogFactory`, wires `Ctrl+C` to a
  `CancellationTokenSource` through `ConsoleCancellation.Register` and awaits the overload below.
- **RunAsync(context, catalog, cancellationToken)**: Parses the arguments (below) and awaits
  `catalog.CleanUpLeftoversAsync(modelId, includePrevious, cancellationToken)`. The library's cleanup is fully
  best-effort and never throws for a failed deletion, so the command needs no exception handling beyond
  cancellation, and a model with nothing to clean up is reported the same way as one whose leftovers were removed.
  The success line is `Cleaned up leftover files for model '{id}' (if any were present).`, or with `--previous`
  `Cleaned up leftover files and the previous bundle for model '{id}' (if any were present).`. An
  `OperationCanceledException` raised before or during the cleanup, while the command's own token is canceled, is
  reported with `WriteError` (`Cleaning up model '{id}' was canceled.`, non-zero exit code) and the command returns
  without propagating.
- **ParseArguments(args)** *(private)*: Exactly one positional model id plus the optional `--previous` flag, in any
  order; any other `--` option, or a second positional argument, is rejected naming that argument.

**Error Handling**: A missing model id, an unsupported option or a second positional argument is an
`ArgumentException` with no parameter name. A `null` context or catalog is an `ArgumentNullException`.

**Dependencies**: `ICliModelCatalog`, `CliModelCatalogFactory`, `ConsoleCancellation` and `Context`.

**Callers**: `CommandDispatch`, through the `RunAsync(Context)` entry point.
