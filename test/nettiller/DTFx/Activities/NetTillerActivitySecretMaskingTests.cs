// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

using LLL.DurableTask.Worker;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// The text of a failed activity, in its failure and in its logs: a secret that only the call knows, here a password that a credential provider answers with, is masked in it as the secrets of the credential domain are.
/// </summary>
/// <remarks>The real client and session factory run over a scripted SSH transport, so the failure passes the pipeline of the client as it does in a host.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivitySecretMaskingTests
{
	private const string CALL_SECRET = "vault-password-58d2-fake";

	private const string MESSAGE = "failure-fake ";

	/// <summary>
	/// Verifies that the failure and the logs of a activity whose connection fails with a message that quotes the password of the call mask it.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenAClassifiedFailureQuotesASecretOfTheCall_ActivityFailureAndLogMaskIt()
	{
		// Arrange
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, static () => new DeviceConnectionException(MESSAGE + CALL_SECRET));
		INetTillerCommandActivities commands = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		DurableTaskFailureException failed = await Assert.ThrowsAsync<DurableTaskFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("uname -r")));

		// Assert
		Assert.Contains(MESSAGE + "***", failed.Message, StringComparison.Ordinal);
		AssertNowhere(capture, failed);
	}

	/// <summary>
	/// Verifies that the failure and the logs of a activity that fails with an exception of no known kind, which is logged whole, mask the password of the call.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenAnUnclassifiedFailureQuotesASecretOfTheCall_ActivityFailureAndLogMaskIt()
	{
		// Arrange
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, static () => new InvalidOperationException(MESSAGE + CALL_SECRET));
		INetTillerCommandActivities commands = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		DurableTaskFailureException failed = await Assert.ThrowsAsync<DurableTaskFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("uname -r")));

		// Assert
		Assert.Contains(MESSAGE + "***", failed.Message, StringComparison.Ordinal);
		Assert.Contains(capture.Entries, static entry => entry.Exception?.Message.Contains(MESSAGE + "***", StringComparison.Ordinal) == true);
		AssertNowhere(capture, failed);
	}

	/// <summary>
	/// Verifies that a failure that a custom activity reports with the message of the exception of its call masks the password of that call, also in an exception that wraps it.
	/// </summary>
	[Fact]
	public async Task CreateLoggedFailure_WithTheMessageAndTheCauseOfAFailedCall_MasksItsSecrets()
	{
		// Arrange
		CapturingLogger capture = new();
		await using ServiceProvider provider = Build(capture, static () => new DeviceConnectionException(MESSAGE + CALL_SECRET));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceConnectionException cause = await Assert.ThrowsAsync<DeviceConnectionException>(
			() => client.SendCommandAsync(new DeviceTarget("sw01.example.net"), "uname -r", cancellationToken: TestContext.Current.CancellationToken));
		InvalidOperationException wrapping = new(cause.Message, cause);

		// Act
		DurableTaskFailureException failed = TestHarness.Executor().CreateLoggedFailure("send_command", "linux", target: null, DeviceErrorCodes.UNKNOWN, wrapping.Message, wrapping);
		Exception logged = ActivityLogExceptionSanitizer.ForLog(wrapping);

		// Assert
		Assert.Contains(MESSAGE + "***", failed.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(CALL_SECRET, failed.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(CALL_SECRET, logged.ToString(), StringComparison.Ordinal);
		Assert.Equal(MESSAGE + CALL_SECRET, cause.Message);
	}

	private static void AssertNowhere(CapturingLogger capture, Exception failed)
	{
		Assert.DoesNotContain(CALL_SECRET, failed.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(capture.Entries);
		Assert.DoesNotContain(capture.Entries, static entry => entry.Message.Contains(CALL_SECRET, StringComparison.Ordinal));
		Assert.DoesNotContain(capture.Entries, static entry => entry.Exception?.ToString().Contains(CALL_SECRET, StringComparison.Ordinal) == true);
	}

	private static ServiceProvider Build(CapturingLogger capture, Func<Exception> failure)
	{
		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(_ => new CapturingLoggerFactory(capture));
		services.AddSingleton(typeof(ILogger<>), typeof(CategoryLogger<>));
		services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		services.AddSingleton<IDeviceTransportFactory>(new FailingTransports(failure));
		services.AddSingleton(TransportDescriptor.ForSshLike());
		services.AddSingleton<IDeviceCredentialProvider>(new VaultCredentials());
		services.Configure<NetTillerOptions>(static options =>
		{
			options.Host = "sw01.example.net";
			options.DeviceType = "linux";
			options.Port = 22;
		});
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		services.AddNetTillerWithDefaultDrivers(configure: null);
		return services.BuildServiceProvider(validateScopes: true);
	}

	private sealed class FailingTransports(Func<Exception> failure) : IDeviceTransportFactory
	{
		public string Name => TestProtocols.SSH;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) => throw failure();
	}

	private sealed class VaultCredentials : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("netops", CALL_SECRET));
	}
}
