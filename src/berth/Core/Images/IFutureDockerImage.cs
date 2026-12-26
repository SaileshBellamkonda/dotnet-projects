// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Images
{
	using System;

	using JetBrains.Annotations;

	/// <summary>
	/// A future image instance.
	/// </summary>
	[PublicAPI]
	public interface IFutureDockerImage : IImage, IFutureResource, IAsyncDisposable;
}
