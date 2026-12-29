// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Fixtures.Containers.Unix;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
[UsedImplicitly]
public sealed class AlpineFixture : IAsyncLifetime
{
	public IContainer Container { get; }
		= new ContainerBuilder(CommonImages.Alpine)
			.WithCommand(CommonCommands.SleepInfinity)
			.WithStartupCallback((_, ct) => Task.Delay(TimeSpan.FromMinutes(1), ct))
			.Build();

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public ValueTask DisposeAsync() => Container.DisposeAsync();
}
