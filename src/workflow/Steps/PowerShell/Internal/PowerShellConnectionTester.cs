// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Tests a connection of type <c>pssh</c> or <c>winrm</c> by opening a session, the way the step does.</summary>
/// <param name="type">The connection type.</param>
/// <param name="targets">Reads and checks the connection.</param>
/// <param name="launcher">Starts pwsh.</param>
/// <param name="options">The unkeyed options: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the server. Who may use the connection is not checked here.</remarks>
internal sealed class PowerShellConnectionTester(
	string type,
	PowerShellTargetReader targets,
	PowerShellLauncher launcher,
	IOptionsMonitor<PowerShellStepOptions> options,
	TimeProvider clock) : IConnectionTester
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(60);

	/// <inheritdoc/>
	public string Type => type;

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What a failure says can quote a secret, so only its kind goes on.")]
	public async ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		long start = clock.GetTimestamp();
		ConnectionFailureReason reason;
		try
		{
			PowerShellStepOptions current = options.CurrentValue;
			PowerShellTarget target = await targets.ReadAsync(connection, current.AllowedHosts, cancellationToken).ConfigureAwait(false);
			PowerShellReport report = await launcher.RunAsync(
				current.PwshPath,
				writer => PowerShellTargetInput.Write(writer, target),
				workingDirectory: null,
				_timeout,
				limit: 1_024,
				cancellationToken).ConfigureAwait(false);
			reason = report.Status switch
			{
				"ok" => ConnectionFailureReason.None,
				"auth" => ConnectionFailureReason.Unauthorized,
				"hostkey" or "version" => ConnectionFailureReason.RequestRefused,
				_ => ConnectionFailureReason.Unreachable,
			};
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			reason = exception is ConnectionException failure ? failure.Reason : ConnectionFailureReason.RequestRefused;
		}

		return new ConnectionTestResult
		{
			Succeeded = reason == ConnectionFailureReason.None,
			Latency = clock.GetElapsedTime(start),
			Reason = reason,
		};
	}
}
