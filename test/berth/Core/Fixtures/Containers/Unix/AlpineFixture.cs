// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Fixtures
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using JetBrains.Annotations;

	using Xunit;

	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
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
