// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Fixtures
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Networks;

	using JetBrains.Annotations;

	using Xunit;

	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
	[UsedImplicitly]
	public sealed class NetworkFixture : IAsyncLifetime
	{
		public INetwork Network { get; }
			= new NetworkBuilder()
				.WithDriver(NetworkDriver.Bridge)
				.WithName(Guid.NewGuid().ToString("D"))
				.Build();

		public async ValueTask InitializeAsync()
		{
			await Network.CreateAsync()
				.ConfigureAwait(false);
		}

		public async ValueTask DisposeAsync()
		{
			await Network.DeleteAsync()
				.ConfigureAwait(false);
		}
	}
}
