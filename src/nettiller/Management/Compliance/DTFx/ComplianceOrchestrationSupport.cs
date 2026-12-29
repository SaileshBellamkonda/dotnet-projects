// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using DurableTask.Core;

namespace GoldBull.NetTiller.Management.Compliance.DTFx;

/// <summary>What the compliance orchestrations share.</summary>
internal static class ComplianceOrchestrationSupport
{
	/// <summary>Creates the activities of a credential domain.</summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="domain">The service key of the domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="retry">How a failed activity is retried, or <see langword="null"/> for the default policy.</param>
	/// <returns>The activity client.</returns>
	public static IComplianceActivities CreateActivities(EOrchestrationContext context, string? domain, DeviceRetryPolicyV2? retry)
	{
		DeviceRetryPolicyV2 effective = retry ?? new DeviceRetryPolicyV2();
		if (effective.MaxAttempts <= 1)
		{
			return context.CreateClient<IComplianceActivities>(domain);
		}

		// No activity changes a device, so a repeat is safe; a failure that no repeat can change is not repeated.
		RetryOptions options = new(effective.FirstInterval, effective.MaxAttempts)
		{
			BackoffCoefficient = effective.BackoffCoefficient,
			MaxRetryInterval = effective.MaxInterval,
			Handle = static exception => !NetTillerFailure.IsNonRetriable(exception),
		};
		return context.CreateRetryableClient<IComplianceActivities>(options, domain);
	}

	/// <summary>Gets the key under which the scan sinks receive the result of a device.</summary>
	/// <param name="instanceId">The id of the orchestration instance.</param>
	/// <param name="source">The inventory source.</param>
	/// <param name="device">The device.</param>
	/// <returns>A hash that stays the same when the activity is delivered again.</returns>
	public static string IdempotencyKey(string instanceId, string source, string device) =>
		Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(instanceId + "\n" + source + "\n" + device)));

	/// <summary>Fails the orchestration when an input cannot be run.</summary>
	/// <param name="valid">Whether the input can be run.</param>
	/// <param name="problem">What is wrong with it.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="valid"/> is <see langword="false"/>.</exception>
	public static void Require(bool valid, string problem)
	{
		if (!valid)
		{
			throw new ArgumentException(problem);
		}
	}

	/// <summary>Checks the limits of a fleet run.</summary>
	/// <param name="maxParallel">The number of devices scanned at a time.</param>
	/// <param name="maxFailurePercent">The share of devices that may fail.</param>
	/// <param name="continueAsNewEvery">The number of devices scanned before the orchestration continues as new.</param>
	/// <exception cref="ArgumentException">Thrown when a limit is out of range.</exception>
	public static void RequireFleetShape(int maxParallel, int maxFailurePercent, int continueAsNewEvery)
	{
		Require(maxParallel >= 1, "The maximum parallelism must be at least 1.");
		Require(maxFailurePercent is >= 0 and <= 100, "The maximum failure percentage must be between 0 and 100.");
		Require(continueAsNewEvery >= 1, "The continue-as-new interval must be at least 1 device.");
	}
}
