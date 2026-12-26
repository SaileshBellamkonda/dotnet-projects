// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Images
{
	using System;

	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// Pre-configured image pull policies.
	/// </summary>
	/// <remarks>
	/// The policy gets null if the engine does not have the image.
	/// </remarks>
	[PublicAPI]
	public static class PullPolicy
	{
		/// <summary>
		/// Gets the policy that never pulls images.
		/// </summary>
		public static Func<ImageInspectResponse?, bool> Never
		{
			get
			{
				return _ => false;
			}
		}

		/// <summary>
		/// Gets the policy that pulls missing images (not cached).
		/// </summary>
		public static Func<ImageInspectResponse?, bool> Missing
		{
			get
			{
				return cachedImage => cachedImage == null;
			}
		}

		/// <summary>
		/// Gets the policy that always pulls images.
		/// </summary>
		public static Func<ImageInspectResponse?, bool> Always
		{
			get
			{
				return _ => true;
			}
		}
	}
}
