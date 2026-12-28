using System;
using System.Collections.Generic;
using System.Text;
using Robust.Shared.Utility;
using OpenToolkit.Graphics.OpenGL4;

namespace Robust.Client.Graphics.Clyde;


// Most draws are queued and only reach GL when the render queue is flushed, so groups have to go through the queue too
// or else the draws end up in whatever group happens to be open at the time of the flush.
internal partial class Clyde
{
    /// <summary>
    /// Names for the <see cref="RenderCommandType.PushDebugGroup"/> commands in the render queue.
    /// </summary>
    private readonly List<string> _queuedDebugGroupNames = new();

    /// <summary>
    /// How many groups from the render queue are currently open in GL.
    /// </summary>
    private int _debugGroupDepth;

    // ANGLE spams console log messages when using debug groups, so let's only use them if we're debugging GL.
    private bool DebugGroupsEnabled =>
#if DEBUG
        _hasGLKhrDebug && _glDebuggerPresent;
#else
        false;
#endif

    /// <summary>
    /// Groups everything drawn until disposal whether it goes through the render queue or not.
    /// </summary>
    /// <remarks>
    /// Direct GL calls made while the render queue isn't empty happen before the queued draws
    /// so those need their own <see cref="DebugGroupImmediate(string)"/>.
    /// </remarks>
    private DebugGroupScope DebugGroup(string name)
    {
        if (!DebugGroupsEnabled)
            return default;

        QueuePushDebugGroup(name);
        EmitLeadingDebugGroups();
        return new DebugGroupScope(this, queued: true);
    }

    /// <inheritdoc cref="DebugGroup(string)"/>
    private DebugGroupScope DebugGroup<T>(string name, T detail)
    {
        return DebugGroupsEnabled ? DebugGroup($"{name}: {detail}") : default;
    }

    /// <summary>
    /// Variant of <see cref="DebugGroup(string)"/> that is left out entirely if nothing gets drawn in it.
    /// Direct GL calls inside need their own <see cref="DebugGroupImmediate(string)"/>.
    /// </summary>
    private DebugGroupScope DebugGroupDeferred(string name)
    {
        if (!DebugGroupsEnabled)
            return default;

        QueuePushDebugGroup(name);
        return new DebugGroupScope(this, queued: true);
    }

    /// <inheritdoc cref="DebugGroupDeferred(string)"/>
    private DebugGroupScope DebugGroupDeferred<T>(string name, T detail)
    {
        return DebugGroupsEnabled ? DebugGroupDeferred($"{name}: {detail}") : default;
    }

    /// <summary>
    /// Groups GL calls that are made directly instead of through the render queue.
    /// The render queue must not be flushed inside this.
    /// </summary>
    private DebugGroupScope DebugGroupImmediate(string name)
    {
        if (!DebugGroupsEnabled)
            return default;

        EmitLeadingDebugGroups();
        return DebugGroupRaw(name);
    }

    /// <inheritdoc cref="DebugGroupImmediate(string)"/>
    private DebugGroupScope DebugGroupImmediate<T>(string name, T detail)
    {
        return DebugGroupsEnabled ? DebugGroupImmediate($"{name}: {detail}") : default;
    }

    /// <summary>
    /// Variant of <see cref="DebugGroupImmediate(string)"/> that doesn't touch the render queue at all
    /// making it usable from other threads and GL contexts.
    /// </summary>
    private DebugGroupScope DebugGroupRaw(string name)
    {
        if (!DebugGroupsEnabled)
            return default;

        GLPushDebugGroup(name);
        return new DebugGroupScope(this, queued: false);
    }

    /// <inheritdoc cref="DebugGroupRaw(string)"/>
    private DebugGroupScope DebugGroupRaw<T>(string name, T detail)
    {
        return DebugGroupsEnabled ? DebugGroupRaw($"{name}: {detail}") : default;
    }

    bool IClydeInternal.DebugGroupsEnabled => DebugGroupsEnabled;

    void IClydeInternal.PushDebugGroup(string name)
    {
        if (DebugGroupsEnabled)
            QueuePushDebugGroup(name);
    }

    void IClydeInternal.PopDebugGroup()
    {
        if (DebugGroupsEnabled)
            QueuePopDebugGroup();
    }

    private void QueuePushDebugGroup(string name)
    {
        BreakBatch();

        ref var command = ref AllocRenderCommand(RenderCommandType.PushDebugGroup);
        command.PushDebugGroup.NameIndex = _queuedDebugGroupNames.Count;
        _queuedDebugGroupNames.Add(name);
    }

    private void QueuePopDebugGroup()
    {
        BreakBatch();

        var count = _queuedRenderCommands.Count;
        if (count == 0)
        {
            EmitPopDebugGroup();
            return;
        }

        // Remove a still-queued matching push if this group performed no draws. State-only commands
        // must remain in their original order: an overlay may set/reset a scissor or shader without drawing.
        var emptyGroupStart = FindEmptyDebugGroupStart(_queuedRenderCommands, static command => command.Type);
        if (emptyGroupStart >= 0)
        {
            var nameIndex = _queuedRenderCommands[emptyGroupStart].PushDebugGroup.NameIndex;
            _queuedRenderCommands.RemoveAt(emptyGroupStart);
            // Names are indexed by commands, so only remove the last name. Any other unused names
            // are discarded when the render queue is cleared, without disturbing live indices.
            if (nameIndex == _queuedDebugGroupNames.Count - 1)
                _queuedDebugGroupNames.RemoveAt(nameIndex);
            return;
        }

        AllocRenderCommand(RenderCommandType.PopDebugGroup);
    }

    /// <summary>
    /// Finds the matching queued push for a group without rendered work. A group whose push was
    /// already emitted (e.g. at a queue flush) cannot be removed and needs a matching pop.
    /// </summary>
    internal static int FindEmptyDebugGroupStart<T>(RefList<T> commands, Func<T, RenderCommandType> getType)
    {
        var depth = 0;
        for (var i = commands.Count - 1; i >= 0; i--)
        {
            switch (getType(commands[i]))
            {
                // Clears also perform rendered work, unlike commands that merely change state.
                case RenderCommandType.DrawBatch:
                case RenderCommandType.Clear:
                    return -1;
                case RenderCommandType.PopDebugGroup:
                    depth++;
                    break;
                case RenderCommandType.PushDebugGroup:
                    if (depth == 0)
                        return i;
                    depth--;
                    break;
            }
        }

        return -1;
    }

    /// <summary>
    /// Opens any queued groups that have no draws queued before them, so that direct GL calls end up inside.
    /// </summary>
    private void EmitLeadingDebugGroups()
    {
        BreakBatch();

        foreach (ref var command in _queuedRenderCommands)
        {
            if (command.Type is not (RenderCommandType.PushDebugGroup or RenderCommandType.PopDebugGroup))
                return;
        }

        ProcessRenderCommands();
        ClearQueuedRenderCommands();
    }

    private void ClearQueuedRenderCommands()
    {
        _queuedRenderCommands.Clear();
        _queuedDebugGroupNames.Clear();
    }

    /// <summary>
    /// Closes any groups left open by an exception in the previous frame.
    /// </summary>
    private void ResetDebugGroups()
    {
        while (_debugGroupDepth > 0)
        {
            EmitPopDebugGroup();
        }
    }

    private void EmitPushDebugGroup(string name)
    {
        GLPushDebugGroup(name);
        _debugGroupDepth += 1;
    }

    private void EmitPopDebugGroup()
    {
        // The matching push may have been dropped along with the render queue.
        if (_debugGroupDepth == 0)
            return;

        GLPopDebugGroup();
        _debugGroupDepth -= 1;
    }

    private void GLPushDebugGroup(string name)
    {
        // OpenToolkit marshals the string as UTF-8. GL expects a byte length, not UTF-16 code units.
        var byteCount = Encoding.UTF8.GetByteCount(name);
        if (_isGLKhrDebugESExtension)
        {
            GL.Khr.PushDebugGroup((DebugSource) DebugSourceExternal.DebugSourceApplication, 0, byteCount, name);
        }
        else
        {
            GL.PushDebugGroup(DebugSourceExternal.DebugSourceApplication, 0, byteCount, name);
        }
    }

    private void GLPopDebugGroup()
    {
        if (_isGLKhrDebugESExtension)
        {
            GL.Khr.PopDebugGroup();
        }
        else
        {
            GL.PopDebugGroup();
        }
    }

    private readonly struct DebugGroupScope(Clyde? clyde, bool queued) : IDisposable
    {
        public void Dispose()
        {
            if (clyde == null)
                return;

            if (queued)
                clyde.QueuePopDebugGroup();
            else
                clyde.GLPopDebugGroup();
        }
    }
}
