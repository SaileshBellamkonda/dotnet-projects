// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.IO;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Tests.Fixtures;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	public static class TestcontainersContainerCancellationTest
	{
		public sealed class Cancel : IClassFixture<AlpineFixture>
		{
			private readonly AlpineFixture _alpineFixture;

			public Cancel(AlpineFixture alpineFixture)
			{
				_alpineFixture = alpineFixture;
			}

			[Fact]
			public async Task Start()
			{
				// Given
				using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

				var expectedExceptions = new[] { typeof(TaskCanceledException), typeof(OperationCanceledException), typeof(TimeoutException), typeof(IOException) };

				// When
				var exception = await Assert.ThrowsAnyAsync<SystemException>(() => _alpineFixture.Container.StartAsync(cts.Token))
					.ConfigureAwait(true);

				// Then
				Assert.Contains(exception.GetType(), expectedExceptions);
			}
		}
	}
}
