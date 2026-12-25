// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Tests.Unit
{
	using GoldBull.Berth.Configurations;
	using Xunit;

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
