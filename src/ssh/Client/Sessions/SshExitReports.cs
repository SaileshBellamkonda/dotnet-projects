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

	/// <summary>
	/// Makes the channel request handlers the connection is started with. A connection takes one handler for a request,
	/// so a registered handler of an exit request is called by the one that keeps the report.
	/// </summary>
	public IReadOnlyList<ISshChannelRequestHandler> Combine(IEnumerable<ISshChannelRequestHandler> registered)
	{
		List<ISshChannelRequestHandler> handlers = [.. registered];

		foreach (string name in (string[])[SshSessionRequestNames.EXIT_STATUS, SshSessionRequestNames.EXIT_SIGNAL])
		{
			int at = handlers.FindIndex(handler => handler.ChannelType == SshChannelTypes.SESSION && handler.RequestName == name);

			if (at < 0)
			{
				handlers.Add(new Handler(this, name, next: null));
			}
			else
			{
				handlers[at] = new Handler(this, name, handlers[at]);
			}
		}

		return handlers;
	}

	public SshExitReport Of(ISshChannel channel) => _reports.GetValue(channel, static _ => new SshExitReport());

	private sealed class Handler(SshExitReports reports, string requestName, ISshChannelRequestHandler? next) : ISshChannelRequestReplyHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		// Only the first report of a channel reaches a handler.
		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			// The report is kept before the registered handler runs, so that nothing it does loses it.
			reports.Of(channel).Exit = SshSessionRequests.ParseExit(request);

			return next?.HandleAsync(channel, request, cancellationToken) ?? ValueTask.FromResult(true);
		}

		public void Replied(ISshChannel channel, SshRequest request, bool succeeded) =>
			(next as ISshChannelRequestReplyHandler)?.Replied(channel, request, succeeded);
	}
}
