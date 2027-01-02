// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Rest.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>Gives a published step its connection, or refuses it.</summary>
/// <remarks>
/// A published definition is written at run time, so the connection has to agree to it: its <c>AllowedSteps</c> names the step, it states the methods and path prefixes it allows, and it is of the definition's type.
/// Every refusal has one message, so a run does not tell which connections a host has; the reason is only in the log of the worker.
/// </remarks>
internal static class RestPublishedConnection
{
	private const string REFUSED = "the connection cannot be used by this published step.";

	public static async ValueTask<ConnectionDefinition> GetAsync(IConnectionSource source, ILogger logger, string name, RestStepTarget target, StepRunContext context)
	{
		ConnectionDefinition connection;
		try
		{
			connection = await source.GetForStepAsync(name, context.StepName, context.CancellationToken).ConfigureAwait(false);
		}
		catch (ConnectionException exception)
		{
			throw Refused(logger, name, target, context, exception.Reason.ToString());
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			// A source throws these for a connection that is there and defined wrongly, which must not read differently.
			throw Refused(logger, name, target, context, "it is not defined correctly");
		}

		// Checked on what the lookup returned: without a list it admits any step, or the owner's steps of a guarded type.
		string? reason = null;
		if (connection.AllowedSteps.Count == 0)
		{
			reason = "its AllowedSteps is empty";
		}
		else if (!Stated(connection, "Limits:AllowedMethods") || !Stated(connection, "Limits:AllowedPathPrefixes"))
		{
			reason = "it does not state both Limits:AllowedMethods and Limits:AllowedPathPrefixes";
		}
		else if (!string.Equals(connection.Type, target.ConnectionType, StringComparison.OrdinalIgnoreCase))
		{
			reason = "it is of another type";
		}

		return reason is null ? connection : throw Refused(logger, name, target, context, reason);
	}

	private static bool Stated(ConnectionDefinition connection, string key)
		=> connection.GetList(key) is { Count: > 0 } entries && !entries.Any(string.IsNullOrWhiteSpace);

	private static RestOperationException Refused(ILogger logger, string name, RestStepTarget target, StepRunContext context, string reason)
	{
		// The name is from the input; the exception keeps only one that a connection can have.
		RestPublishedLog.ConnectionRefused(logger, context.StepName ?? string.Empty, new ConnectionException(name, ConnectionFailureReason.StepNotAllowed).ConnectionName, reason);
		return new RestCall(target).Final(REFUSED);
	}
}
