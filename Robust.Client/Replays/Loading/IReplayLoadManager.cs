using System;
using System.Threading.Tasks;
using Robust.Client.Replays.Commands;
using Robust.Client.Replays.Playback;
using Robust.Shared.ContentPack;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.Replays;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Robust.Client.Replays.Loading;

[NotContentImplementable]
public interface IReplayLoadManager
{
    public void Initialize();

    /// <summary>
    /// Load metadata information from a replay's yaml file.
    /// </summary>
    /// <param name="fileReader">A reader containing the replay files. The caller retains ownership.</param>
    public MappingDataNode? LoadYamlMetadata(IReplayFileReader fileReader);

    /// <summary>
    /// Async task that loads up a replay for playback. Note that this will have some side effects, such as loading
    /// networked resources and prototypes. These resources are not tracked or automatically unloaded.
    /// </summary>
    /// <remarks>
    /// This task is intended to be used with a <see cref="Job{T}"/> so that the loading can happen over several frame
    /// updates.
    /// </remarks>
    /// <param name="fileReader">A reader containing the replay files. Ownership is transferred to the replay data on success; disposed on loading failure.</param>
    /// <param name="callback">A callback delegate that invoked to provide information about the current loading
    /// progress. This callback can be used to invoke <see cref="Job{T}.SuspendIfOutOfTime"/>. </param>
    Task<ReplayData> LoadReplayAsync(IReplayFileReader fileReader, LoadReplayCallback callback);

    /// <summary>
    /// Async task that loads the initial state of a replay, including spawning and initializing all entities. Note that
    /// this will have some side effects, such as loading networked resources and prototypes. These resources are not
    /// tracked or automatically unloaded.
    /// </summary>
    /// <remarks>
    /// This task is intended to be used with a <see cref="Job{T}"/> so that the loading can happen over several frame
    /// updates, otherwise, you could simply start a replay via <see cref="IReplayPlaybackManager.StartReplay"/>..
    /// </remarks>
    /// <param name="callback">A callback delegate that invoked to provide information about the current loading
    /// progress. This callback can be used to invoke <see cref="Job{T}.SuspendIfOutOfTime"/>. </param>
    Task StartReplayAsync(ReplayData data, LoadReplayCallback callback);

    /// <summary>
    /// Convenience function that combines <see cref="LoadReplayAsync"/> and <see cref="StartReplayAsync"/>.
    /// </summary>
    /// <remarks>
    /// This task is intended to be used with a <see cref="Job{T}"/> so that the loading can happen over several frame
    /// updates.
    /// </remarks>
    /// <param name="fileReader">A reader containing the replay files. Ownership is transferred to playback on success; disposed on loading failure.</param>
    /// <param name="callback">A callback delegate that invoked to provide information about the current loading
    /// progress. This callback can be used to invoke <see cref="Job{T}.SuspendIfOutOfTime"/>. </param>
    Task LoadAndStartReplayAsync(IReplayFileReader fileReader, LoadReplayCallback? callback = null);

    /// <summary>
    /// Legacy fire-and-forget version of <see cref="LoadAndStartReplayWithOverrideAsync"/>. Failures are logged.
    /// </summary>
    void LoadAndStartReplay(IReplayFileReader fileReader);

    /// <summary>
    /// Invoke <see cref="LoadOverride"/> if registered; otherwise await normal replay loading and startup.
    /// The caller can observe synchronous override failures and default loading failures through this task.
    /// A successful override owns the reader and reports any later job failures itself.
    /// </summary>
    Task LoadAndStartReplayWithOverrideAsync(IReplayFileReader fileReader);

    /// <summary>
    /// Event that can be used to override the default replay loading behaviour.
    /// </summary>
    /// <remarks>
    /// Only one handler may own the reader. If multiple handlers are registered when loading starts,
    /// none is called and the loader disposes the reader. A handler that throws before returning must
    /// not retain the reader; after a normal return it is solely responsible for disposal.
    /// E.g., this could be used to make the <see cref="ReplayLoadCommand"/> switch to some loading screen with an async
    /// load job, rather than just hanging the client.
    /// </remarks>
    event Action<IReplayFileReader>? LoadOverride;
}

public delegate Task LoadReplayCallback(float current, float max, LoadingState state, bool forceSuspend);

/// <summary>
/// Enum used to indicate loading progress.
/// </summary>
public enum LoadingState : byte
{
    ReadingFiles,
    ProcessingFiles,
    Spawning,
    Initializing,
    Starting,
}

