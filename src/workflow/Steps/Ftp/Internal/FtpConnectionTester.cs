// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Authentication;

using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Tests an <c>ftp</c> connection by signing in, the way the Ftp steps do.</summary>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>
/// The result holds a reason and no text of the server. Who may use the connection is not checked here: the caller knows the step and looks the
/// connection up for it.
/// </remarks>
internal sealed class FtpConnectionTester(FtpConnector connector, IOptionsMonitor<FtpStepOptions> options, TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	/// <inheritdoc/>
	public string Type => FtpConnector.TYPE;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so only its kind goes on.")]
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		try
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(_timeout);
			IFtpConnection session = await connector.OpenAsync(connection, options.CurrentValue.AllowPlaintext, [], timeout.Token).ConfigureAwait(false);
			await session.DisposeAsync().ConfigureAwait(false);
			return Result(ConnectionFailureReason.None, start);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			return Result(ReasonOf(exception), start);
		}
	}

	private static ConnectionFailureReason ReasonOf(Exception exception) => exception switch
	{
		ConnectionException failure => failure.Reason,
		FtpReplyLimitException => ConnectionFailureReason.ResponseTooLarge,
		FtpAuthenticationException => ConnectionFailureReason.Unauthorized,
		SocketException or IOException => ConnectionFailureReason.Unreachable,
		OperationCanceledException or TimeoutException => ConnectionFailureReason.Timeout,
		// No TLS, a certificate that is not accepted, or a setting that cannot be used: nothing was permitted to be sent
		AuthenticationException or FtpSecurityNotAvailableException or InvalidOperationException or NotSupportedException
			=> ConnectionFailureReason.RequestRefused,
		_ => ConnectionFailureReason.Rejected,
	};

	private ConnectionTestResult Result(ConnectionFailureReason reason, long start) => new()
	{
		Succeeded = reason == ConnectionFailureReason.None,
		Latency = clock.GetElapsedTime(start),
		Reason = reason,
	};
}
