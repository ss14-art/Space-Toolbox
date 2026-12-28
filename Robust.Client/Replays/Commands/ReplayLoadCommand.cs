using System;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using JetBrains.Annotations;
using Robust.Client.Replays.Loading;
using Robust.Client.Replays.Playback;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Replays;
using Robust.Shared.Utility;

namespace Robust.Client.Replays.Commands;

[UsedImplicitly]
public sealed partial class ReplayLoadCommand : BaseReplayCommand
{
    [Dependency] private IResourceManager _resMan = default!;
    [Dependency] private IReplayLoadManager _loadMan = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IFileDialogManager _fileDialog = default!;

    public override string Command => IReplayPlaybackManager.LoadCommand;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (PlaybackManager.Replay != null)
        {
            shell.WriteError(LocalizationManager.GetString("cmd-replay-error-already-loaded"));
            return;
        }

        if (args.Length > 1)
        {
            shell.WriteError(Loc.GetString("cmd-invalid-arg-number-error"));
            return;
        }

        if (_client.RunLevel != ClientRunLevel.Initialize && _client.RunLevel != ClientRunLevel.SinglePlayerGame)
        {
            shell.WriteError(Loc.GetString("cmd-replay-error-run-level"));
            return;
        }

        if (args.Length == 0)
        {
            LoadFromFileDialog(shell);
            return;
        }

        var file = new ResPath(_cfg.GetCVar(CVars.ReplayDirectory)) / args[0];
        if (!_resMan.UserData.Exists(file))
        {
            shell.WriteError(Loc.GetString("cmd-error-file-not-found", ("file", file)));
            return;
        }

        LoadFromPath(shell, file);
    }

    private async void LoadFromPath(IConsoleShell shell, ResPath file)
    {
        try
        {
            await LoadReplayStreamAsync(_resMan.UserData.OpenRead(file));
        }
        catch (Exception e)
        {
            shell.WriteError($"Failed to load replay: {e.Message}");
        }
    }

    private async void LoadFromFileDialog(IConsoleShell shell)
    {
        try
        {
            var stream = await _fileDialog.OpenFile(
                new FileDialogFilters(new FileDialogFilters.Group("zip")),
                FileAccess.Read);
            if (stream == null)
                return; // Cancelled.

            // Things may have changed while the dialog was open.
            if (PlaybackManager.Replay != null)
            {
                stream.Dispose();
                shell.WriteError(LocalizationManager.GetString("cmd-replay-error-already-loaded"));
                return;
            }

            if (_client.RunLevel != ClientRunLevel.Initialize && _client.RunLevel != ClientRunLevel.SinglePlayerGame)
            {
                stream.Dispose();
                shell.WriteError(Loc.GetString("cmd-replay-error-run-level"));
                return;
            }

            await LoadReplayStreamAsync(stream);
        }
        catch (Exception e)
        {
            shell.WriteError($"Failed to load replay: {e.Message}");
        }
    }

    private async Task LoadReplayStreamAsync(Stream stream)
    {
        // The reader takes ownership of the stream, including when opening a corrupt archive fails.
        var provider = ReplayFileReaderZip.OpenArchive(stream, ReplayConstants.ReplayZipFolder);
        await _loadMan.LoadAndStartReplayWithOverrideAsync(provider);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1)
            return CompletionResult.Empty;

        var dir = new ResPath(_cfg.GetCVar(CVars.ReplayDirectory)) / args[0];
        dir = dir.ToRootedPath();
        var opts = CompletionHelper.UserFilePath(dir.CanonPath, _resMan.UserData);

        return CompletionResult.FromHintOptions(opts, Loc.GetString("cmd-replay-load-hint"));
    }
}

