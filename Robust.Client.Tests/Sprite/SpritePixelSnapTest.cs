using System.Numerics;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Graphics.Clyde;
using Robust.Shared.Maths;

namespace Robust.Client.Tests.Sprite;

[TestFixture]
public sealed class SpritePixelSnapTest
{
    [Test]
    public void ScaledRenderedLayerNeedsPixelSnap()
    {
        var sprite = new SpriteComponent();
        var layer = new SpriteComponent.Layer
        {
            Texture = new TestTexture((32, 32)),
        };
        sprite.Layers.Add(layer);

        Assert.That(Clyde.NeedsPixelSnap(sprite), Is.False);
        layer._scale = new Vector2(1.2f, 1f);
        Assert.That(Clyde.NeedsPixelSnap(sprite), Is.True);
        layer._visible = false;
        Assert.That(Clyde.NeedsPixelSnap(sprite), Is.False);
        layer._visible = true;
        layer.CopyToShaderParameters = new SpriteComponent.CopyToShaderParameters("other-layer");
        Assert.That(Clyde.NeedsPixelSnap(sprite), Is.False);
    }

    [Test]
    public void WholeSpriteScaleStillNeedsPixelSnap()
    {
        var sprite = new SpriteComponent { scale = new Vector2(0.8f, 0.8f) };
        Assert.That(Clyde.NeedsPixelSnap(sprite), Is.True);
    }

    private sealed class TestTexture(Vector2i size) : Texture(size)
    {
        public override Color GetPixel(int x, int y) => Color.Black;
    }
}
