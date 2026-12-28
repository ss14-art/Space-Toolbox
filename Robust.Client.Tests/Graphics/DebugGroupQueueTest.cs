using NUnit.Framework;
using Robust.Client.Graphics.Clyde;
using Robust.Shared.Utility;
using Command = Robust.Client.Graphics.Clyde.Clyde.RenderCommandType;

namespace Robust.Client.Tests.Graphics;

[TestFixture]
public sealed class DebugGroupQueueTest
{
    private static int FindEmpty(params Command[] commands)
    {
        var list = new RefList<Command>();
        foreach (var command in commands)
            list.Add(command);

        return Clyde.FindEmptyDebugGroupStart(list, static command => command);
    }

    [Test]
    public void StateOnlyGroupCanBeRemoved()
    {
        Assert.That(FindEmpty(Command.PushDebugGroup), Is.Zero);
        Assert.That(FindEmpty(Command.DrawBatch, Command.PushDebugGroup,
            Command.Scissor, Command.Viewport, Command.RenderTarget, Command.ProjViewMatrix), Is.EqualTo(1));
    }

    [Test]
    public void RenderedWorkKeepsGroup()
    {
        Assert.That(FindEmpty(Command.PushDebugGroup, Command.DrawBatch, Command.Scissor), Is.EqualTo(-1));
        Assert.That(FindEmpty(Command.PushDebugGroup, Command.Clear), Is.EqualTo(-1));
    }

    [Test]
    public void NestedGroupsMatchCorrectPush()
    {
        Assert.That(FindEmpty(Command.PushDebugGroup, Command.DrawBatch,
            Command.PushDebugGroup, Command.Scissor), Is.EqualTo(2));
        Assert.That(FindEmpty(Command.PushDebugGroup, Command.PushDebugGroup,
            Command.Scissor, Command.PopDebugGroup), Is.Zero);
        Assert.That(FindEmpty(Command.PushDebugGroup, Command.PushDebugGroup,
            Command.DrawBatch, Command.PopDebugGroup), Is.EqualTo(-1));
    }

    [Test]
    public void GroupAlreadyEmittedNeedsPop()
    {
        Assert.That(FindEmpty(Command.Scissor, Command.Viewport), Is.EqualTo(-1));
        Assert.That(FindEmpty(Command.PopDebugGroup, Command.Scissor), Is.EqualTo(-1));
    }
}
