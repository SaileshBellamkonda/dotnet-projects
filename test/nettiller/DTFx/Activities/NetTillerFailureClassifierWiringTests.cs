// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LLL.DurableTask.Worker;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests that the failure classifiers a host registers with <c>AddFailureClassifier</c> reach the activities: an activity that is built by the container maps a foreign exception to the code of the category the classifiers
/// give it, and, without a classifier, to the unknown code it always got.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureClassifierWiringTests
{
	private static ServiceProvider Build(bool withClassifier, Action<INetTillerBuilder>? configure = null)
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the fake.
		services.AddSingleton<INetTillerClient>(new FakeNetTillerClient { OnSendCommand = static (_, _, _) => throw new VendorException() });
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(static options =>
		{
			options.Host = "10.0.0.1";
			options.DeviceType = "cisco_ios";
			options.Username = "automation";
			options.Password = "not-a-real-password";
		});
		if (withClassifier)
		{
			_ = builder.AddFailureClassifier<ReadFailureClassifier>();
		}

		configure?.Invoke(builder);

		services.AddDurableTaskWorker(static worker => worker.AddNetTillerActivities());
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Verifies that an activity fails with the code of the category that a registered classifier gives a foreign exception.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandV2Async_WithAClassifierThatKnowsTheForeignFailure_FailsWithTheCodeOfItsCategory()
	{
		// Arrange
		await using ServiceProvider provider = Build(withClassifier: true);
		INetTillerCommandActivities activities = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandV2Async(new DeviceCommandRequestV2("show version"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:{DeviceErrorCodes.READ_FAILED}] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, as the control of the test above, that without a classifier the same failure is an unknown one, which for a command that may change the device is the code that is not repeated.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandV2Async_WithoutAClassifier_FailsWithTheUnknownAfterChangeCode()
	{
		// Arrange
		await using ServiceProvider provider = Build(withClassifier: false);
		INetTillerCommandActivities activities = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.SendCommandV2Async(new DeviceCommandRequestV2("show version"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:UnknownAfterChange] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a foreign failure that a classifier reads as a timeout follows the intent like a timeout of any other origin, whatever the classifier says about repeating it.
	/// </summary>
	/// <param name="intent">The intent of the request.</param>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceCommandIntent.MayChange, "[NT:TimeoutAfterChange] ")]
	[InlineData(DeviceCommandIntent.ReadOnly, "[NT:Timeout] ")]
	public async Task SendCommandV2Async_WithAClassifierThatReadsATimeout_FollowsTheIntent(DeviceCommandIntent intent, string code)
	{
		// Arrange
		await using ServiceProvider provider = Build(withClassifier: false, static builder => builder.AddFailureClassifier<ReadTimeoutClassifier>());
		INetTillerCommandActivities steps = provider.GetRequiredService<INetTillerCommandActivities>();

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Intent = intent })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith(code, failure.Message, StringComparison.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ReadTimeoutClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is VendorException ? new FailureClassification(NetTillerFailureKind.ReadTimeout, IsRetriable: true, DeviceStateImpact.Unknown) : null;
	}

	private sealed class VendorException : Exception
	{
		public VendorException()
		{
		}

		public VendorException(string message)
			: base(message)
		{
		}

		public VendorException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class ReadFailureClassifier : IFailureClassifier
	{
		public FailureClassification? Classify(Exception exception) => exception is VendorException ? new FailureClassification(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.Unknown) : null;
	}
}
