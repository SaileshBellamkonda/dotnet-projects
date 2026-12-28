// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using GoldBull.Workflow.Engine;

namespace GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps;

internal sealed partial class NetConfSteps
{
	private const string CONFIG_REFUSED = "The configuration is not one or more well-formed elements within the limit, without a document type declaration.";

	private const string TARGET_REFUSED = "The datastore is not one that the step changes.";

	private const string OPERATION_UNKNOWN = "The default operation is not one that the step knows.";

	private const string KEY_REQUIRED = "A configuration that creates data needs an idempotency key of at most 256 characters.";

	private const string TIMEOUT_REFUSED = "The confirm timeout must be at least one second.";

	private const string PERSIST_ID_REFUSED = "The persist id is not 16 to 256 ASCII letters, digits, dots, underscores, tildes or hyphens.";

	/// <inheritdoc/>
	public async Task<NetConfApplyChangeStepResultV1> ApplyChangeAsync(NetConfApplyChangeStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_APPLY_CHANGE_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, step, target, request.Target is NetConfStepDatastore.Running or NetConfStepDatastore.Candidate ? null : TARGET_REFUSED);
		IReadOnlyList<XElement> elements = Elements(runner, step, target, request.ConfigXml, request.DefaultOperation, request.IdempotencyKey);

		// A repeat of a create is refused by the device, so the running configuration is read first. Saving to startup and a replace of the datastore are never skipped.
		bool check = !request.DryRun && !request.SaveToStartup && request.DefaultOperation != NetConfStepDefaultOperation.Replace
			&& NetConfData.Creates(elements) && NetConfData.CanBeProven(elements);

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				if (check && await HoldsAsync(runner, step, target, elements, token).ConfigureAwait(false))
				{
					return new NetConfApplyChangeStepResultV1(false, false) { AlreadyApplied = true };
				}

				NetConfEditRequest edit = Edit(request.ConfigXml, request.Target, request.DefaultOperation, request.Validate, request.DryRun) with { SaveToStartup = request.SaveToStartup };
				NetConfResult result = await Guard(runner, step, target, () => _client.ApplyChangeAsync(target, edit, token)).ConfigureAwait(false);
				bool executed = result.PlannedText is null;
				return new NetConfApplyChangeStepResultV1(executed, executed) { PlannedText = Planned(runner, result), Warnings = Warnings(runner, result) };
			},
			_writes,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfApplyConfirmedStepResultV1> ApplyConfirmedAsync(NetConfApplyConfirmedStepRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_APPLY_CONFIRMED_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, step, target, request.ConfirmTimeoutSeconds >= 1 ? null : TIMEOUT_REFUSED);
		_ = Elements(runner, step, target, request.ConfigXml, request.DefaultOperation, request.IdempotencyKey);

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				string? persist = PersistToken(context, request);
				NetConfEditRequest edit = Edit(request.ConfigXml, NetConfStepDatastore.Candidate, request.DefaultOperation, request.Validate, request.DryRun) with { PersistToken = persist, ContinuePending = persist is not null };
				NetConfResult result = await Guard(runner, step, target, () => _client.ApplyConfirmedAsync(target, edit, TimeSpan.FromSeconds(request.ConfirmTimeoutSeconds), token)).ConfigureAwait(false);
				bool executed = result.PlannedText is null;
				return new NetConfApplyConfirmedStepResultV1(executed, executed, result.PersistId) { PlannedText = Planned(runner, result), Warnings = Warnings(runner, result) };
			},
			_commits,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfConfirmCommitStepResultV1> ConfirmCommitAsync(NetConfConfirmCommitStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_CONFIRM_COMMIT_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, step, target, request.PersistId is { } id && PersistId().IsMatch(id) ? null : PERSIST_ID_REFUSED);

		IReadOnlyList<XElement>? expected = null;
		if (request.ExpectedConfigXml is not null)
		{
			IReadOnlyList<XElement>? parsed = NetConfData.Parse(request.ExpectedConfigXml, NetConfStepConstants.MAX_CONFIG_LENGTH);
			Refuse(runner, step, target, parsed is null ? CONFIG_REFUSED : null);
			expected = NetConfData.Unwrap(parsed!);
		}

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				try
				{
					NetConfResult result = await Guard(runner, step, target, () => _client.ConfirmCommitAsync(target, request.PersistId, cancellationToken: token)).ConfigureAwait(false);
					bool executed = result.PlannedText is null;
					return new NetConfConfirmCommitStepResultV1(executed, executed) { Warnings = Warnings(runner, result) };
				}
				catch (DeviceConfigException) when (expected is not null && NetConfData.CanBeProven(expected))
				{
					// A commit that was confirmed already has no token any more; only the data tells it from one that was reverted.
					if (await HoldsAsync(runner, step, target, expected, token).ConfigureAwait(false))
					{
						return new NetConfConfirmCommitStepResultV1(true, false) { AlreadyConfirmed = true };
					}

					throw;
				}
			},
			_writes,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfCancelCommitStepResultV1> CancelCommitAsync(NetConfCancelCommitStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_CANCEL_COMMIT_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);
		Refuse(runner, step, target, request.PersistId is { } id && PersistId().IsMatch(id) ? null : PERSIST_ID_REFUSED);

		IReadOnlyList<XElement>? cancelled = null;
		if (request.CancelledConfigXml is not null)
		{
			IReadOnlyList<XElement>? parsed = NetConfData.Parse(request.CancelledConfigXml, NetConfStepConstants.MAX_CONFIG_LENGTH);
			Refuse(runner, step, target, parsed is null ? CONFIG_REFUSED : null);
			cancelled = NetConfData.Unwrap(parsed!);
		}

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				try
				{
					NetConfResult result = await Guard(runner, step, target, () => _client.CancelCommitAsync(target, request.PersistId, cancellationToken: token)).ConfigureAwait(false);
					return new NetConfCancelCommitStepResultV1(result.PlannedText is null) { Warnings = Warnings(runner, result) };
				}
				catch (DeviceConfigException) when (cancelled is not null && NetConfData.CanBeProven(cancelled))
				{
					// A token that is gone says nothing about what happened to the commit; only a reply that lacks the data proves that the change is not in effect.
					string? running = await ReadRunningAsync(runner, step, target, cancelled, token).ConfigureAwait(false);
					if (running is not null && !NetConfData.Holds(running, cancelled))
					{
						return new NetConfCancelCommitStepResultV1(false) { AlreadyCancelled = true };
					}

					throw;
				}
			},
			_writes,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<NetConfDiscardChangesStepResultV1> DiscardChangesAsync(NetConfDiscardChangesStepRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DeviceStepRunner runner = _context.Runner;
		string step = NetConfStepConstants.STEP_NETCONF_DISCARD_CHANGES_NAME;
		DeviceTarget target = runner.ResolveTarget(request.Connection);

		return await runner.RunAsync(
			step,
			target,
			async token =>
			{
				NetConfResult result = await Guard(runner, step, target, () => _client.DiscardChangesAsync(target, cancellationToken: token)).ConfigureAwait(false);
				return new NetConfDiscardChangesStepResultV1(result.PlannedText is null) { Warnings = Warnings(runner, result) };
			},
			_writes,
			cancellationToken).ConfigureAwait(false);
	}

	private static IReadOnlyList<XElement> Elements(DeviceStepRunner runner, string step, DeviceTarget target, string config, NetConfStepDefaultOperation operation, string? key)
	{
		Refuse(runner, step, target, Enum.IsDefined(operation) ? null : OPERATION_UNKNOWN);
		IReadOnlyList<XElement>? parsed = NetConfData.Parse(config, NetConfStepConstants.MAX_CONFIG_LENGTH);
		Refuse(runner, step, target, parsed is null ? CONFIG_REFUSED : null);
		IReadOnlyList<XElement> elements = NetConfData.Unwrap(parsed!);
		bool usable = !string.IsNullOrWhiteSpace(key) && key.Length <= NetConfStepConstants.MAX_IDEMPOTENCY_KEY_LENGTH;
		Refuse(runner, step, target, usable || !NetConfData.Creates(elements) ? null : KEY_REQUIRED);
		return elements;
	}

	// The same for every delivery of one request by one execution, and not to be guessed from the device: the key is the random identifier of the execution.
	private static string? PersistToken(StepRunContext? context, NetConfApplyConfirmedStepRequestV1 request)
	{
		if (context?.Instance.ExecutionId is not { Length: > 0 } execution)
		{
			return null;
		}

		string identity = string.Join('\n', context.Instance.InstanceId, context.StepName, JsonPayloadSerializer.Default.Serialize(request));
		return Base64Url.EncodeToString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(execution), Encoding.UTF8.GetBytes(identity)));
	}

	// The read is of the running configuration: what a change left there is what it did, whichever datastore it edited.
	private async Task<bool> HoldsAsync(DeviceStepRunner runner, string step, DeviceTarget target, IReadOnlyList<XElement> elements, CancellationToken cancellationToken) =>
		NetConfData.Holds(await ReadRunningAsync(runner, step, target, elements, cancellationToken).ConfigureAwait(false), elements);

	private async Task<string?> ReadRunningAsync(DeviceStepRunner runner, string step, DeviceTarget target, IReadOnlyList<XElement> elements, CancellationToken cancellationToken)
	{
		NetConfFilter filter = new() { Subtree = NetConfData.FilterOf(elements) };
		NetConfResult held = await Guard(runner, step, target, () => _client.GetConfigAsync(target, NetConfDatastore.Running, filter, cancellationToken)).ConfigureAwait(false);
		return held.Xml;
	}

	private static NetConfEditRequest Edit(string config, NetConfStepDatastore target, NetConfStepDefaultOperation operation, bool validate, bool dryRun) => new()
	{
		ConfigXml = config,
		Target = ToClient(target),
		DefaultOperation = operation switch
		{
			NetConfStepDefaultOperation.Replace => NetConfDefaultOperation.Replace,
			NetConfStepDefaultOperation.None => NetConfDefaultOperation.None,
			_ => NetConfDefaultOperation.Merge,
		},
		Validate = validate,
		DryRun = dryRun,
	};

	private static string? Planned(DeviceStepRunner runner, NetConfResult result) => runner.BoundOutput(result.PlannedText).Text;

	private static NetConfStepWarningV1[] Warnings(DeviceStepRunner runner, NetConfResult result) =>
		[.. result.Errors.Select(warning => new NetConfStepWarningV1(runner.Scrub(warning.Tag), warning.Message is null ? null : runner.SafeMessage(warning.Message)))];

	[GeneratedRegex(@"^[A-Za-z0-9._~\-]{16,256}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PersistId();
}
