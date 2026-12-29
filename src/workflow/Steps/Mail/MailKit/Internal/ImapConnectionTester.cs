// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using MailKit.Net.Imap;
using MailKit.Security;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>Tests an <c>imap</c> connection by signing in, the way the mailbox steps do.</summary>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the server. Who may use the connection is not checked here: the caller knows the step and looks the
/// connection up for it.
/// </remarks>
internal sealed class ImapConnectionTester(ImapConnector connector, TimeProvider clock) : IConnectionTester
{
	private const int REPLY_BYTES = 1024 * 1024;

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => ImapConnector.TYPE;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so only its kind goes on.")]
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		using ServerReadLimit limit = new(REPLY_BYTES);
		try
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(_timeout);
			ImapClient client = await connector.OpenAsync(connection, limit, [], timeout.Token).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable clientScope = client.ConfigureAwait(false);
			await ImapConnector.CloseAsync(client).ConfigureAwait(false);
			return Result(ConnectionFailureReason.None, start);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			return Result(limit.Exceeded ? ConnectionFailureReason.ResponseTooLarge : ReasonOf(exception), start);
		}
	}

	private static ConnectionFailureReason ReasonOf(Exception exception) => exception switch
	{
		ConnectionException failure => failure.Reason,
		AuthenticationException or SaslException => ConnectionFailureReason.Unauthorized,
		SocketException or IOException => ConnectionFailureReason.Unreachable,
		OperationCanceledException or TimeoutException => ConnectionFailureReason.Timeout,
		// No TLS, or a setting that cannot be used: nothing was permitted to be sent
		SslHandshakeException or NotSupportedException or InvalidOperationException => ConnectionFailureReason.RequestRefused,
		_ => ConnectionFailureReason.Rejected,
	};

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
