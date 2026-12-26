// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Configurations;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
	public static class OperatingSystemTest
	{
		public sealed class UnixTest
		{
			[Fact]
			public void NormalizePath()
			{
				IOperatingSystem os = new Unix();
				Assert.Equal("/foo/bar", os.NormalizePath("\\foo\\bar"));
			}
		}

		public sealed class WindowsTest
		{
			[Fact]
			public void NormalizePath()
			{
				IOperatingSystem os = new Windows();
				Assert.Equal("\\foo\\bar", os.NormalizePath("/foo/bar"));
			}
		}
	}
}
