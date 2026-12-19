// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental operation runner

using System.Collections.Concurrent;
using System.Text.Json;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The text of a failure of a runner operation, wherever it leaves the process: the secrets of the call and of the credential domain are masked in it, while the exception that the caller gets is left as it was thrown.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationRunnerSecretMaskingTests
{
	// The token of the call of the rig, under a name of its own so that nothing else holds it.
	private const string CALL_SECRET = "call-secret-7be1-fake";

	private const string DOMAIN_SECRET = "domain-secret-90ac-fake";

	private const string MESSAGE = "failure-fake ";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the log of an open whose connect step fails masks the token of the call, and that the caller gets the exception as it was thrown.
	/// </summary>
	[Fact]
	public async Task OpenEndpoint_ConnectFailureQuotesASecretOfTheCall_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		DeviceConnectionException failure = new(MESSAGE + CALL_SECRET);

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Runner.OpenEndpointAsync(Failing(rig, failure), Ct).AsTask());

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(MESSAGE + CALL_SECRET, thrown.Message);
		AssertMasked(rig, CALL_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that both logs of a one-shot operation whose connect step fails, the one of the connect step and the one of the operation, mask the token of the call.
	/// </summary>
	[Fact]
	public async Task Run_ConnectFailureQuotesASecretOfTheCall_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		DeviceConnectionException failure = new(MESSAGE + CALL_SECRET);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(
			() => rig.Runner.RunAsync(Failing(rig, failure), OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct).AsTask());

		// Assert
		AssertMasked(rig, CALL_SECRET, expected: 2);
	}

	/// <summary>
	/// Verifies that the log of an operation on an open lease whose work fails masks the token of the call of the lease.
	/// </summary>
	[Fact]
	public async Task RunOnALease_WorkFailureQuotesASecretOfTheCall_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		await using DeviceEndpointLease lease = await rig.Runner.OpenEndpointAsync(Request(rig), Ct);
		DeviceReadException failure = new(MESSAGE + CALL_SECRET);

		// Act
		DeviceReadException thrown = await Assert.ThrowsAsync<DeviceReadException>(
			() => rig.Runner.RunAsync<string>(lease, OperationRunnerRig.Read, (_, _) => throw failure, Ct).AsTask());

		// Assert
		Assert.Equal(MESSAGE + CALL_SECRET, thrown.Message);
		AssertMasked(rig, CALL_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a connection test masks the token of the call in its log and in the error of its result, which is data that leaves the call as a log does.
	/// </summary>
	[Fact]
	public async Task Probe_ConnectFailureQuotesASecretOfTheCall_GivesItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();

		// Act
		DeviceProbeResult result = await rig.Runner.ProbeAsync(Failing(rig, new DeviceConnectionException(MESSAGE + CALL_SECRET)), Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.StartsWith(MESSAGE, result.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(CALL_SECRET, result.Error, StringComparison.Ordinal);
		AssertMasked(rig, CALL_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a secret that a credential provider answered with, which the target of the call never held, is masked.
	/// </summary>
	[Fact]
	public async Task Run_CredentialsOfAProvider_MasksTheirSecrets()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(services => services.AddSingleton<IDeviceCredentialProvider>(new FixedCredentials(CALL_SECRET)))
			.GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest request = rig.NewRequest();
		request = request with { Target = request.Target with { Credentials = null }, Connect = static (_, _) => throw new DeviceConnectionException(MESSAGE + CALL_SECRET) };

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => runner.RunAsync(request, OperationRunnerRig.Read, OperationRunnerRig.ReadWork, Ct).AsTask());

		// Assert
		AssertMasked(rig, CALL_SECRET, expected: 2);
	}

	/// <summary>
	/// Verifies that the secrets of the credential domain, which are not the credentials of the call, are masked as well.
	/// </summary>
	[Fact]
	public async Task Run_FailureQuotesASecretOfTheDomain_LogsItMasked()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(configure: static options => options.Password = DOMAIN_SECRET).GetRequiredService<IDeviceOperationRunner>();

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			() => runner.RunAsync<string>(Request(rig), OperationRunnerRig.Read, static (_, _) => throw new DeviceReadException(MESSAGE + DOMAIN_SECRET), Ct).AsTask());

		// Assert
		AssertMasked(rig, DOMAIN_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a failure that happens before the credentials of the call are known, as of a credential provider, is masked for the secrets of the domain.
	/// </summary>
	[Fact]
	public async Task OpenEndpoint_CredentialProviderFails_MasksTheSecretsOfTheDomain()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		IDeviceOperationRunner runner = rig.Build(
			services => services.AddSingleton<IDeviceCredentialProvider>(new FailingCredentials(MESSAGE + DOMAIN_SECRET)),
			static options => options.Password = DOMAIN_SECRET).GetRequiredService<IDeviceOperationRunner>();
		DeviceEndpointRequest request = rig.NewRequest();
		request = request with { Target = request.Target with { Credentials = null } };

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => runner.OpenEndpointAsync(request, Ct).AsTask());

		// Assert
		AssertMasked(rig, DOMAIN_SECRET, expected: 1);
	}

	/// <summary>
	/// Verifies that a secret that stands where a long message is cut off is masked before the message is cut, so that no part of it is left in the log or in the transcript.
	/// </summary>
	[Fact]
	public async Task Run_SecretWhereTheMessageIsCut_LeavesNoPartOfIt()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		string message = MESSAGE + new string('x', 227) + " " + CALL_SECRET;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			() => rig.Build(services => services.AddSingleton(rig.Sinks.Transcripts))
				.GetRequiredService<IDeviceOperationRunner>()
				.RunAsync<string>(Request(rig), OperationRunnerRig.Read, (_, _) => throw new DeviceReadException(message), Ct)
				.AsTask());

		// Assert
		string part = CALL_SECRET[..8];
		Assert.Contains(rig.Sinks.LogEntries, static entry => entry.Text.Contains(MESSAGE, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.LogEntries, entry => entry.Text.Contains(part, StringComparison.Ordinal));
		Assert.Contains(rig.Sinks.TranscriptEntries, static entry => entry.Text?.Contains(MESSAGE, StringComparison.Ordinal) == true);
		Assert.DoesNotContain(rig.Sinks.TranscriptEntries, entry => entry.Text?.Contains(part, StringComparison.Ordinal) == true);
	}

	/// <summary>
	/// Verifies that a message whose secrets cannot be asked for is left out of the log, not written as it is.
	/// </summary>
	[Fact]
	public async Task Run_SecretsCannotBeRead_LogsNoMessage()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		FailingContributor contributor = new();
		IDeviceOperationRunner runner = rig.Build(services => services.AddSingleton<ISecretsContributor>(contributor)).GetRequiredService<IDeviceOperationRunner>();

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			() => runner.RunAsync<string>(
				Request(rig),
				OperationRunnerRig.Read,
				(_, _) =>
				{
					contributor.Fails = true;
					throw new DeviceReadException(MESSAGE + CALL_SECRET);
				},
				Ct).AsTask());

		// Assert
		Assert.Contains(rig.Sinks.LogEntries, static entry => entry.Text.Contains("failed. DeviceType=", StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.LogEntries, static entry => entry.Text.Contains(MESSAGE, StringComparison.Ordinal));
		Assert.DoesNotContain(rig.Sinks.LogEntries, static entry => entry.Text.Contains(CALL_SECRET, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the spans of a failed operation, their status, their events and their attributes, the health snapshot, the tags of the metrics and the audit events hold nothing of the failure's message.
	/// </summary>
	[Fact]
	public async Task Run_FailureQuotesASecretOfTheCall_NoOtherSinkHoldsTheMessage()
	{
		// Arrange
		await using OperationRunnerRig rig = new();
		ConcurrentQueue<string?> spans = new();
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity =>
			{
				spans.Enqueue(activity.StatusDescription);
				foreach (KeyValuePair<string, object?> tag in activity.TagObjects.Concat(activity.Events.SelectMany(static item => item.Tags)))
				{
					spans.Enqueue(tag.Value?.ToString());
				}
			},
		};
		ActivitySource.AddActivityListener(listener);
		ServiceProvider provider = rig.Build();

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadException>(
			() => provider.GetRequiredService<IDeviceOperationRunner>()
				.RunAsync<string>(Request(rig), OperationRunnerRig.Read, static (_, _) => throw new DeviceReadException(MESSAGE + CALL_SECRET), Ct)
				.AsTask());

		// Assert
		List<string?> written =
		[
			.. spans,
			.. rig.Sinks.Measurements.SelectMany(static measurement => measurement.Tags.Values).Select(static value => value?.ToString()),
			.. rig.Sinks.AuditEvents.Select(static auditEvent => JsonSerializer.Serialize(auditEvent)),
			JsonSerializer.Serialize(provider.GetRequiredService<NetTillerHealth>().GetSnapshot()),
		];
		Assert.NotEmpty(spans);
		Assert.NotEmpty(rig.Sinks.AuditEvents);
		Assert.DoesNotContain(written, static text => text?.Contains(MESSAGE, StringComparison.Ordinal) == true);
		Assert.DoesNotContain(written, static text => text?.Contains(CALL_SECRET, StringComparison.Ordinal) == true);
	}

	private static DeviceEndpointRequest Request(OperationRunnerRig rig)
	{
		DeviceEndpointRequest request = rig.NewRequest();
		return request with { Target = request.Target with { Credentials = new DeviceCredentials { Token = CALL_SECRET } } };
	}

	private static DeviceEndpointRequest Failing(OperationRunnerRig rig, Exception failure) => Request(rig) with { Connect = (_, _) => throw failure };

	// The log entries that carry the message of the failure: each holds the mask where the secret stood, and no entry of the log holds the secret.
	private static void AssertMasked(OperationRunnerRig rig, string secret, int expected)
	{
		Assert.DoesNotContain(rig.Sinks.LogEntries, entry => entry.Text.Contains(secret, StringComparison.Ordinal));
		string[] quoting = [.. rig.Sinks.LogEntries.Select(static entry => entry.Text).Where(static text => text.Contains(MESSAGE, StringComparison.Ordinal))];
		Assert.Equal(expected, quoting.Length);
		Assert.All(quoting, static text => Assert.EndsWith(MESSAGE + "***", text, StringComparison.Ordinal));
	}

	private sealed class FixedCredentials(string token) : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials { Token = token });
	}

	private sealed class FailingCredentials(string message) : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			throw new DeviceAuthenticationException(message);
	}

	private sealed class FailingContributor : ISecretsContributor
	{
		internal bool Fails { get; set; }

		public IEnumerable<string?> GetSecrets() => Fails ? throw new InvalidOperationException("No secrets.") : [];
	}
}
