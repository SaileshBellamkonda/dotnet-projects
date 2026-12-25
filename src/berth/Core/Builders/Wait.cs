// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using GoldBull.Berth.Configurations;

	using JetBrains.Annotations;

	/// <summary>
	/// Container platform specific wait strategies.
	/// </summary>
	[PublicAPI]
	public static class Wait
	{
		/// <summary>
		/// Returns the pre-configured wait strategies for Unix containers.
		/// </summary>
		/// <returns>Implementation of <see cref="IWaitForContainerOS" /> for Unix containers.</returns>
		[PublicAPI]
		public static IWaitForContainerOS ForUnixContainer()
		{
			return new WaitForContainerUnix();
		}

		/// <summary>
		/// Returns the pre-configured wait strategies for Windows containers.
		/// </summary>
		/// <returns>Implementation of <see cref="IWaitForContainerOS" /> for Windows containers.</returns>
		[PublicAPI]
		public static IWaitForContainerOS ForWindowsContainer()
		{
			return new WaitForContainerWindows();
		}
	}
}
