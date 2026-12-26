// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Networks
{
	using System;

	using JetBrains.Annotations;

	/// <summary>
	/// A network instance.
	/// </summary>
	[PublicAPI]
	public interface INetwork : IFutureResource, IAsyncDisposable
	{
		/// <summary>
		/// Gets the name.
		/// </summary>
		/// <exception cref="InvalidOperationException">Network has not been created.</exception>
		[NotNull]
		string Name { get; }
	}
}
