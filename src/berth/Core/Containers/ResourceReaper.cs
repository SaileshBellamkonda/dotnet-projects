// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;

	using GoldBull.Berth.Clients;

	using JetBrains.Annotations;

	/// <summary>
	/// The session whose resources are removed when the test process ends.
	/// </summary>
	/// <remarks>A script process on the host does the removal; see the on/off setting of the resource reaper.</remarks>
	[PublicAPI]
	public static class ResourceReaper
	{
		/// <summary>
		/// The label that holds the session id of a resource.
		/// </summary>
		public const string ResourceReaperSessionLabel = TestcontainersClient.TestcontainersLabel + ".resource-reaper-session";

		/// <summary>
		/// The label that names the process that owns the session of a resource.
		/// </summary>
		internal const string SessionOwnerLabel = TestcontainersClient.TestcontainersLabel + ".berth-owner";

		/// <summary>
		/// Gets the session id of this process.
		/// </summary>
		/// <value>The session id.</value>
		[PublicAPI]
		public static Guid DefaultSessionId { get; }
			= Guid.NewGuid();
	}
}
