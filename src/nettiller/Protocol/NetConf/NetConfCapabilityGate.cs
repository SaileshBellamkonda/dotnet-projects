// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// What each operation and option needs of the server, checked before anything is sent (RFC 6241 sections 7.2, 7.3 and 8). Of <c>:confirmed-commit</c> only 1.1 is taken: <c>persist</c> is new in it.
/// </summary>
internal static class NetConfCapabilityGate
{
	internal static void RequireDatastore(NetConfCapabilities held, NetConfDatastore datastore)
	{
		if (datastore == NetConfDatastore.Candidate)
		{
			Require(held.SupportsCandidate, "candidate");
		}
		else if (datastore == NetConfDatastore.Startup)
		{
			Require(held.SupportsStartup, "startup");
		}
	}

	internal static void RequireXPath(NetConfCapabilities held) => Require(held.SupportsXPath, "xpath");

	internal static void RequireValidate(NetConfCapabilities held) => Require(held.SupportsValidate, "validate");

	internal static void RequireConfirmedCommit(NetConfCapabilities held)
	{
		Require(held.SupportsCandidate, "candidate");
		Require(held.SupportsConfirmedCommit, "confirmed-commit");
	}

	/// <summary>Checks the target and the options of an edit.</summary>
	internal static void RequireEdit(NetConfCapabilities held, NetConfEditRequest request)
	{
		if (request.Target == NetConfDatastore.Running)
		{
			Require(held.SupportsWritableRunning, "writable-running");
		}
		else
		{
			RequireDatastore(held, request.Target);
		}

		// Section 7.2: test-option may be there only with :validate:1.1.
		if (request.TestOption is not null || request.Validate)
		{
			RequireValidate(held);
		}

		if (request.ErrorOption == NetConfErrorOption.RollbackOnError)
		{
			Require(held.SupportsRollbackOnError, "rollback-on-error");
		}

		if (request.SaveToStartup)
		{
			RequireDatastore(held, NetConfDatastore.Startup);
		}
	}

	private static void Require(bool held, string capability)
	{
		if (!held)
		{
			throw new DeviceUnsupportedException($"The NETCONF server does not advertise the {capability} capability.");
		}
	}
}
