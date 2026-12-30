// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>Tests a connection of type <c>ldap</c> by signing in.</summary>
/// <remarks>The result holds a reason and no text of the server. Who may use the connection is not checked here.</remarks>
internal sealed class LdapConnectionTester(
	LdapSettingsReader settingsReader, LdapSessions sessions, IOptionsMonitor<LdapStepOptions> options, TimeProvider clock) : IConnectionTester
{
	public string Type => LdapSettingsReader.TYPE;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so only its kind goes on.")]
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		ConnectionFailureReason reason = ConnectionFailureReason.None;
		try
		{
			LdapSettings settings = await settingsReader.ReadAsync(connection, options.CurrentValue, cancellationToken).ConfigureAwait(false);
			(await sessions.OpenAsync(settings, cancellationToken).ConfigureAwait(false)).Dispose();
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			reason = exception switch
			{
				LdapSessionException failure => failure.Reason,
				ConnectionException failure => failure.Reason,
				TimeoutException => ConnectionFailureReason.Timeout,
				_ => ConnectionFailureReason.RequestRefused,
			};
		}

		return new ConnectionTestResult
		{
			Succeeded = reason == ConnectionFailureReason.None,
			Latency = clock.GetElapsedTime(start),
			Reason = reason,
		};
	}
}
