// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System.Collections.Generic;
	using System.Globalization;

	using GoldBull.Berth.Builders;

	/// <summary>
	/// Names the instances of compose services.
	/// </summary>
	/// <remarks>
	/// A service can run more than one container (see <see cref="ComposeBuilder.WithScaledService" />), and each of them
	/// is one instance, numbered from 1.
	/// </remarks>
	internal static class ComposeServiceName
	{
		/// <summary>
		/// The label that contains the Docker Compose service name.
		/// </summary>
		public const string ServiceLabel = "com.docker.compose.service";

		/// <summary>
		/// The label that contains the number of the container within the Docker
		/// Compose service.
		/// </summary>
		public const string ContainerNumberLabel = "com.docker.compose.container-number";

		/// <summary>
		/// The instance that a Docker Compose service name addresses if no instance is
		/// set.
		/// </summary>
		public const ushort FirstInstance = 1;

		/// <summary>
		/// Gets the display name of a Docker Compose service instance, e.g. <c>web-2</c>.
		/// </summary>
		/// <param name="serviceName">The Docker Compose service name.</param>
		/// <param name="instance">The number of the container within the Docker Compose service.</param>
		/// <returns>The display name of the Docker Compose service instance.</returns>
		public static string GetDisplayName(string serviceName, ushort instance)
		{
			return serviceName + "-" + instance.ToString(CultureInfo.InvariantCulture);
		}
	}
}
