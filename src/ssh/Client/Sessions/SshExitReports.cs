// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>How the program of one channel ended, once the server said so.</summary>
internal sealed class SshExitReport
{
	/// <summary>Gets or sets what the server reported; it is set before the channel counts as closed.</summary>
	public SshSessionExit? Exit { get; set; }
}

/// <summary>
/// The <c>exit-status</c> and <c>exit-signal</c> requests of one connection, kept for each channel. A channel takes no
/// handler after it was opened, so the connection is given these when it starts.
/// </summary>
/// <remarks>Specification: RFC 4254 section 6.10.</remarks>
internal sealed class SshExitReports
{
	private readonly ConditionalWeakTable<ISshChannel, SshExitReport> _reports = [];

	/// <summary>Gets the handlers the connection is started with.</summary>
	public IReadOnlyList<ISshChannelRequestHandler> Handlers =>
		[new Handler(this, SshSessionRequestNames.EXIT_STATUS), new Handler(this, SshSessionRequestNames.EXIT_SIGNAL)];

	public SshExitReport Of(ISshChannel channel) => _reports.GetValue(channel, static _ => new SshExitReport());

	private sealed class Handler(SshExitReports reports, string requestName) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		// Only the first report of a channel reaches a handler.
		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			reports.Of(channel).Exit = SshSessionRequests.ParseExit(request);

			return ValueTask.FromResult(true);
		}
	}
}
