// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations
{
	using System;
	using JetBrains.Annotations;

	/// <summary>
	/// Windows operating system.
	/// </summary>
	[PublicAPI]
	public sealed class Windows : IOperatingSystem
	{
		static Windows()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Windows" /> class.
		/// </summary>
		[PublicAPI]
		public Windows()
		{
		}

		/// <summary>
		/// Gets the <see cref="IOperatingSystem" /> instance.
		/// </summary>
		public static IOperatingSystem Instance { get; }
			= new Windows();

		/// <inheritdoc />
		public string NormalizePath(string path)
		{
			return path?.Replace('/', '\\');
		}
	}
}
