// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Threading;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Images;
	using Microsoft.Extensions.Logging;

	/// <summary>
	/// Resource Reaper states.
	/// </summary>
	public enum ResourceReaperState
	{
		/// <summary>
		/// <see cref="ResourceReaper" /> is created.
		/// </summary>
		Created,

		/// <summary>
		/// <see cref="ResourceReaper" /> initializes the TCP connection to Ryuk.
		/// </summary>
		InitializingConnection,

		/// <summary>
		/// <see cref="ResourceReaper" /> maintains the TCP connection to Ryuk.
		/// </summary>
		/// <remarks>
		/// <see cref="ResourceReaper.GetAndStartNewAsync(IDockerEndpointAuthenticationConfiguration, IImage, IMount, ILogger, bool, TimeSpan, CancellationToken)" /> will complete now.
		/// </remarks>
		MaintainingConnection,

		/// <summary>
		/// The connection to Ryuk has been terminated and Ryuk is going to clean up all associated Docker resources.
		/// </summary>
		ConnectionTerminated,
	}
}
