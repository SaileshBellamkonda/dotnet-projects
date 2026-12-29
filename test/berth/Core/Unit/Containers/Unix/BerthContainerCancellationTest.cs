// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Containers.Unix;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public static class BerthContainerCancellationTest
{
	public sealed class Cancel(AlpineFixture alpineFixture) : IClassFixture<AlpineFixture>
	{
		private readonly AlpineFixture _alpineFixture = alpineFixture;

		[Fact]
		public async Task Start()
		{
			// Given
			using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

			Type[] expectedExceptions = [typeof(TaskCanceledException), typeof(OperationCanceledException), typeof(TimeoutException), typeof(IOException)];

			// When
			SystemException exception = await Assert.ThrowsAnyAsync<SystemException>(() => _alpineFixture.Container.StartAsync(cts.Token))
				.ConfigureAwait(true);

			// Then
			Assert.Contains(exception.GetType(), expectedExceptions);
		}
	}
}
