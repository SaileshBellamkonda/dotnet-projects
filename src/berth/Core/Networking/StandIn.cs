#nullable enable

using System;

using GoldBull.Berth.Models;

namespace GoldBull.Berth.Networking;

/// <summary>
/// What a route needs for one stand-in.
/// </summary>
/// <param name="Parameters">The image and command of the stand-in container.</param>
/// <param name="Resources">What runs outside the container for it, disposed when the stand-in is removed.</param>
/// <param name="ReadyMessage">The text the container writes once it listens, or <see langword="null" /> when it listens at once.</param>
internal sealed record StandIn(CreateContainerParameters Parameters, IAsyncDisposable? Resources = null, string? ReadyMessage = null);
