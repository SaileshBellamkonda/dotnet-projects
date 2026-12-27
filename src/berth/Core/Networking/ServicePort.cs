#nullable enable

namespace GoldBull.Berth.Networking;

/// <summary>
/// A port that a container publishes on its host.
/// </summary>
/// <param name="ContainerPort">The port the service listens on in the container.</param>
/// <param name="Protocol">The protocol, as the engine names it: <c>tcp</c>, <c>udp</c> or <c>sctp</c>.</param>
/// <param name="HostPort">The port of the engine host that leads to it.</param>
internal sealed record ServicePort(ushort ContainerPort, string Protocol, ushort HostPort);
