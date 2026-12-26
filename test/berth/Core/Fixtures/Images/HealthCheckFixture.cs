// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Fixtures
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.IO;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Images;

	using JetBrains.Annotations;

	using Xunit;

	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The asynchronous test lifetime releases the resource.")]
	[UsedImplicitly]
	public sealed class HealthCheckFixture : IImage, IAsyncLifetime
	{
		private readonly IFutureDockerImage _image = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory(Path.Combine(Directory.GetCurrentDirectory(), "Assets", "healthWaitStrategy"))
			.Build();

		public string Repository => _image.Repository;

		public string? Registry => _image.Registry;

		public string? Tag => _image.Tag;

		public string? Digest => _image.Digest;

		public string? Platform => _image.Platform;

		public string FullName => _image.FullName;

		public string? GetHostname()
		{
			return _image.GetHostname();
		}

		public bool MatchLatestOrNightly()
		{
			return _image.MatchLatestOrNightly();
		}

		public bool MatchVersion(Predicate<string?> predicate)
		{
			return _image.MatchVersion(predicate);
		}

		public bool MatchVersion(Predicate<Version> predicate)
		{
			return _image.MatchVersion(predicate);
		}

		public async ValueTask InitializeAsync()
		{
			await _image.CreateAsync()
				.ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			await _image.DeleteAsync()
				.ConfigureAwait(false);
		}
	}
}
