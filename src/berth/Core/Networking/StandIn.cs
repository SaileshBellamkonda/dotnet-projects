#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;

namespace GoldBull.Berth.Networking;

/// <summary>
/// What a route needs for one stand-in.
/// </summary>
/// <param name="Parameters">The image and command of the stand-in container.</param>
/// <param name="Resources">What runs outside the container for it, disposed when the stand-in is removed.</param>
/// <param name="ReadyMessage">The text the container writes once it listens, or <see langword="null" /> when it listens at once.</param>
/// <param name="ConnectPort">The published port of the container that <paramref name="Connect" /> takes.</param>
/// <param name="Connect">
/// Connects to the started container, given the host port of <paramref name="ConnectPort" />, and returns what has to be
/// disposed when the stand-in is removed; <see langword="null" /> when the stand-in forwards by itself.
/// </param>
internal sealed record StandIn(
	CreateContainerParameters Parameters,
	IAsyncDisposable? Resources = null,
	string? ReadyMessage = null,
	ushort ConnectPort = 0,
	Func<ushort, CancellationToken, Task<IAsyncDisposable>>? Connect = null);
