// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Fixtures
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;

	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
	public sealed class WaitUntilFiveSecondsPassedFixture : IWaitUntil
	{
		private readonly long _timestamp = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeSeconds();

		public Task<bool> UntilAsync(IContainer container)
		{
			return Task.FromResult(new DateTimeOffset(DateTime.UtcNow).ToUnixTimeSeconds() > _timestamp + 5);
		}
	}
}
