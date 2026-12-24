// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// What the compliance workflows share. Everything here is replayed, so it reads no clock and makes no random value.
/// </summary>
internal static class ComplianceWorkflowSupport
{
	/// <summary>Creates the steps of a credential domain.</summary>
	/// <param name="context">The context of the run.</param>
	/// <param name="domain">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="retry">How often a failed step is repeated, or <see langword="null"/> for the default policy.</param>
	/// <returns>The client of the steps.</returns>
	public static IComplianceSteps CreateSteps(WorkflowRunContext context, string? domain, DeviceRetryPolicyV2? retry)
	{
		DeviceRetryPolicyV2 effective = retry ?? new DeviceRetryPolicyV2();
		if (effective.MaxAttempts <= 1)
		{
			return context.CreateClient<IComplianceSteps>(domain);
		}

		// No step changes a device, so a repeat is safe; a failure that no repeat can change is not repeated.
		StepRetryPolicy policy = new(effective.FirstInterval, effective.MaxAttempts)
		{
			BackoffCoefficient = effective.BackoffCoefficient,
			MaxRetryInterval = effective.MaxInterval,
			ShouldRetry = static exception => !NetTillerFailure.IsNonRetriable(exception),
		};
		return context.CreateRetryableClient<IComplianceSteps>(policy, domain);
	}

	/// <summary>Gets the key under which the scan sinks receive the result of one device scan.</summary>
	/// <param name="instanceId">The id of the device scan.</param>
	/// <param name="source">The inventory source.</param>
	/// <param name="device">The device.</param>
	/// <returns>64 hexadecimal characters, so that a sink can use the key as a file name whatever the three texts hold.</returns>
	public static string IdempotencyKey(string instanceId, string source, string device) =>
		Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(instanceId + "\n" + source + "\n" + device)));

	/// <summary>Refuses an input that the workflow cannot run.</summary>
	/// <param name="valid">Whether the input passed.</param>
	/// <param name="problem">What is wrong when it did not.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="valid"/> is <see langword="false"/>.</exception>
	public static void Require(bool valid, string problem)
	{
		if (!valid)
		{
			throw new ArgumentException(problem);
		}
	}

	/// <summary>Refuses the shape of a fleet run that cannot make progress.</summary>
	/// <param name="maxParallel">The number of devices scanned at the same time.</param>
	/// <param name="maxFailurePercent">The share of failed devices that stops the run when it is passed.</param>
	/// <param name="continueAsNewEvery">The number of devices after which the run starts a new history.</param>
	/// <exception cref="ArgumentException">Thrown when one of the three is out of range.</exception>
	public static void RequireFleetShape(int maxParallel, int maxFailurePercent, int continueAsNewEvery)
	{
		Require(maxParallel >= 1, "The maximum parallelism must be at least 1.");
		Require(maxFailurePercent is >= 0 and <= 100, "The maximum failure percentage must be between 0 and 100.");
		Require(continueAsNewEvery >= 1, "The continue-as-new interval must be at least 1 device.");
	}
}
