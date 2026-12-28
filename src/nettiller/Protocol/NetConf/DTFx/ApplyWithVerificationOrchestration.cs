// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Applies a confirmed change, reads the running configuration back, and confirms the commit when the change is there or cancels it when it is not.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6241 sections 7.1 and 8.4. The orchestration decides only on its input and on the results and failures of its activities. It reads no clock, calls no device and holds no lock: each activity is one session.
/// </para>
/// <para>
/// An orchestration that stops between the apply and the confirmation leaves a commit that the device reverts at its timeout.
/// </para>
/// </remarks>
[Orchestration(Name = NetConfOrchestrationNames.ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_NAME, Version = NetConfOrchestrationNames.ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ApplyWithVerificationOrchestration : OrchestrationBase<NetConfApplyWithVerificationInputV1, NetConfApplyWithVerificationResultV1>
{
	private const int READ_ATTEMPTS = 3;

	private static readonly TimeSpan _readRetryInterval = TimeSpan.FromSeconds(5);

	/// <inheritdoc/>
	protected override async Task<NetConfApplyWithVerificationResultV1> ExecuteAsync(EOrchestrationContext context, NetConfApplyWithVerificationInputV1 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		IReadOnlyList<XElement> expected = Expected(input);

		INetConfActivities activities = context.CreateClient<INetConfActivities>(input.ServiceKey);
		string persistId;
		try
		{
			NetConfApplyConfirmedActivityResultV1 applied = await activities.ApplyConfirmedAsync(new NetConfApplyConfirmedActivityRequestV1(input.ConfigXml, input.Connection)
			{
				DefaultOperation = input.DefaultOperation,
				Validate = input.Validate,
				ConfirmTimeoutSeconds = input.ConfirmTimeoutSeconds,
				IdempotencyKey = input.IdempotencyKey,
			}).ConfigureAwait(true);
			persistId = applied.PersistId!;
		}
		catch (DurableTaskFailedException exception)
		{
			return new(NetConfApplyWithVerificationOutcome.NotApplied, CodeOf(exception));
		}

		string? readFailure = null;
		bool holds = false;
		try
		{
			RetryOptions retry = new(_readRetryInterval, READ_ATTEMPTS) { Handle = static exception => !NetTillerFailure.IsNonRetriable(exception) };
			NetConfGetConfigActivityResultV1 read = await context.CreateRetryableClient<INetConfActivities>(retry, input.ServiceKey)
				.GetConfigAsync(new NetConfGetConfigActivityRequestV1(NetConfActivityDatastore.Running, NetConfData.FilterOf(expected), input.Connection))
				.ConfigureAwait(true);
			holds = NetConfData.Holds(read.Data, expected);
		}
		catch (DurableTaskFailedException exception)
		{
			readFailure = CodeOf(exception);
		}

		try
		{
			if (holds)
			{
				// The expected configuration lets a second delivery of a confirmation that succeeded succeed again.
				_ = await activities.ConfirmCommitAsync(new NetConfConfirmCommitActivityRequestV1(persistId, input.Connection) { ExpectedConfigXml = input.ExpectedConfigXml ?? input.ConfigXml }).ConfigureAwait(true);
				return new(NetConfApplyWithVerificationOutcome.Confirmed);
			}

			_ = await activities.CancelCommitAsync(new NetConfCancelCommitActivityRequestV1(persistId, input.Connection) { CancelledConfigXml = input.ExpectedConfigXml ?? input.ConfigXml }).ConfigureAwait(true);
			return new(NetConfApplyWithVerificationOutcome.Cancelled, readFailure);
		}
		catch (DurableTaskFailedException exception)
		{
			string code = CodeOf(exception);
			return new(NetConfApplyWithVerificationOutcome.Unresolved, holds ? code : readFailure, holds ? null : code);
		}
	}

	// Checked before anything is sent: a change that cannot be read back must not be applied.
	private static IReadOnlyList<XElement> Expected(NetConfApplyWithVerificationInputV1 input)
	{
		IReadOnlyList<XElement>? parsed = NetConfData.Parse(input.ExpectedConfigXml ?? input.ConfigXml, NetConfActivityConstants.MAX_CONFIG_LENGTH);
		IReadOnlyList<XElement>? expected = parsed is null ? null : NetConfData.Unwrap(parsed);
		return expected is { Count: > 0 } && NetConfData.CanBeProven(expected)
			? expected
			: throw new ArgumentException("The configuration to verify must be elements with a namespace that use only the merge and create operations; name it in ExpectedConfigXml when the change uses another.", nameof(input));
	}

	private static string CodeOf(DurableTaskFailedException exception) => NetTillerFailure.TryGetCode(exception, out string? code) ? code : DeviceErrorCodes.UNKNOWN;
}
