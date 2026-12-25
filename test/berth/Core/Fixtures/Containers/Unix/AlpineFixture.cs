// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Tests.Fixtures
{
	using System;
	using System.Threading.Tasks;
	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Testing;
	using GoldBull.Berth.Containers;
	using JetBrains.Annotations;
	using Xunit;

	[UsedImplicitly]
	public sealed class AlpineFixture : IAsyncLifetime
	{
		public IContainer Container { get; }
			= new ContainerBuilder(CommonImages.Alpine)
				.WithCommand(CommonCommands.SleepInfinity)
				.WithStartupCallback((_, ct) => Task.Delay(TimeSpan.FromMinutes(1), ct))
				.Build();

		public ValueTask InitializeAsync()
		{
			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync()
		{
			return Container.DisposeAsync();
		}
	}
}
