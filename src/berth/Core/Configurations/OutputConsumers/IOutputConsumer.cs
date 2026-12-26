// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.IO;

	/// <summary>
	/// Receives the output of the Testcontainer.
	/// </summary>
	public interface IOutputConsumer : IDisposable
	{
		/// <summary>
		/// Gets a value indicating whether the <see cref="IOutputConsumer" /> is enabled or not.
		/// </summary>
		bool Enabled { get; }

		/// <summary>
		/// Gets the stream that receives stdout.
		/// </summary>
		Stream Stdout { get; }

		/// <summary>
		/// Gets the stream that receives stderr.
		/// </summary>
		Stream Stderr { get; }
	}
}
