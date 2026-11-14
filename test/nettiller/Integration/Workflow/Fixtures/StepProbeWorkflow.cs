// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The input of <see cref="StepProbeWorkflow"/>: which step to schedule and its request (exactly one of the three requests is set, matching <see cref="Operation"/>).
/// </summary>
/// <param name="Operation">The step: <c>upload</c>, <c>download</c> or <c>commit</c>.</param>
internal sealed record StepProbeInput(string Operation) : BaseInput
{
	/// <summary>Gets the credential domain whose steps are scheduled; <see langword="null"/> for the default one.</summary>
	public string? ServiceKey { get; init; }

	/// <summary>Gets the request of <c>NetTiller/File/Upload</c>.</summary>
	public DeviceFileUploadRequestV2? Upload { get; init; }

	/// <summary>Gets the request of <c>NetTiller/File/Download</c>.</summary>
	public DeviceFileDownloadRequestV2? Download { get; init; }

	/// <summary>Gets the request of <c>NetTiller/Config/Commit</c>.</summary>
	public DeviceConfigCommitRequestV2? Commit { get; init; }
}

/// <summary>
/// What <see cref="StepProbeWorkflow"/> returns: the result of the step, or the error code and reason of its failure, exactly as a workflow of a consumer sees them.
/// </summary>
internal sealed record StepProbeResult : BaseResult
{
	/// <summary>Gets the result of an upload or a download.</summary>
	public DeviceFileTransferResultV2? Transfer { get; init; }

	/// <summary>Gets the result of a commit.</summary>
	public DeviceConfigCommitResultV2? Commit { get; init; }

	/// <summary>Gets the <see cref="DeviceErrorCodes"/> value of the failed step, or <see langword="null"/> when it succeeded.</summary>
	public string? ErrorCode { get; init; }

	/// <summary>Gets the failure reason of the step (as the engine delivers it, with its <c>[NT:Code]</c> prefix), or <see langword="null"/> when it succeeded.</summary>
	public string? Reason { get; init; }
}

/// <summary>
/// A test-only workflow that schedules, by name, one NetTiller step that no product workflow schedules (<c>File/Upload</c>, <c>File/Download</c>, <c>Config/Commit</c>) and returns what a consumer's
/// own workflow would see: the result, or the code of the failure. It has no retry and no policy of its own, so what comes back is what the step did.
/// </summary>
[Workflow(Name = NAME, Version = VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class StepProbeWorkflow : WorkflowBase<StepProbeInput, StepProbeResult>
{
	/// <summary>The registered name.</summary>
	public const string NAME = "nt-it-test/StepProbe";

	/// <summary>The registered version.</summary>
	public const string VERSION = "1.0";

	/// <inheritdoc/>
	protected override async Task<StepProbeResult> ExecuteAsync(WorkflowRunContext context, StepProbeInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		try
		{
			switch (input.Operation)
			{
				case "upload":
					return new StepProbeResult { Transfer = await context.CreateClient<INetTillerFileSteps>(input.ServiceKey).UploadFileV2Async(input.Upload!).ConfigureAwait(true) };
				case "download":
					return new StepProbeResult { Transfer = await context.CreateClient<INetTillerFileSteps>(input.ServiceKey).DownloadFileV2Async(input.Download!).ConfigureAwait(true) };
				case "commit":
					return new StepProbeResult { Commit = await context.CreateClient<INetTillerConfigSteps>(input.ServiceKey).CommitConfigV2Async(input.Commit!).ConfigureAwait(true) };
				default:
					throw new ArgumentException($"Unknown operation '{input.Operation}'.", nameof(input));
			}
		}
		catch (StepFailedException failure)
		{
			return new StepProbeResult
			{
				ErrorCode = NetTillerFailure.TryGetCode(failure, out string? code) ? code : DeviceErrorCodes.UNKNOWN,
				Reason = failure.Message,
			};
		}
	}
}
