// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	/// <summary>
	/// The Resource Reaper did not start or did not accept a filter.
	/// </summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception keeps the constructors of the public API it was copied with.")]
	public sealed class ResourceReaperException : Exception
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ResourceReaperException" /> class.
		/// </summary>
		/// <param name="message">The message that describes the failure.</param>
		public ResourceReaperException(string message)
			: base(message)
		{
		}
	}
}
