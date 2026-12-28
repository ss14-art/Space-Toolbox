using Robust.Shared.Serialization;

namespace Robust.Server.Serialization;

internal sealed partial class ServerRobustSerializer : RobustSerializer
{
    protected override bool ValidateBitArrayBackingLength => true;
}
