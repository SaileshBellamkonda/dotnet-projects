// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using Xunit;

	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
	[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
	[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name states what the type stands for in the tests.")]
	public static class GuardTest
	{
		public static class NullPreconditions
		{
			public sealed class DoNotThrowException
			{
				[Fact]
				public void IfNull()
				{
					var exception = Record.Exception(() => Guard.Argument<object>(null!, nameof(IfNull)).Null());
					Assert.Null(exception);
				}

				[Fact]
				public void IfNotNull()
				{
					var exception = Record.Exception(() => Guard.Argument(new object(), nameof(IfNotNull)).NotNull());
					Assert.Null(exception);
				}

				[Fact]
				public void ThrowIf()
				{
					var exception = Record.Exception(() => Guard.Argument(new object(), nameof(ThrowIf)).ThrowIf(_ => false, _ => new ArgumentException()));
					Assert.Null(exception);
				}
			}

			public sealed class ThrowArgumentException
			{
				[Fact]
				public void IfNull()
				{
					Assert.Throws<ArgumentException>(() => Guard.Argument<object>(null!, nameof(IfNull)).NotNull());
				}

				[Fact]
				public void IfNotNull()
				{
					Assert.Throws<ArgumentException>(() => Guard.Argument(new object(), nameof(IfNotNull)).Null());
				}

				[Fact]
				public void ThrowIf()
				{
					Assert.Throws<ArgumentException>(() => Guard.Argument(new object(), nameof(ThrowIf)).ThrowIf(_ => true, _ => new ArgumentException()));
				}
			}
		}

		public static class StringPreconditions
		{
			public sealed class DoNotThrowException
			{
				[Fact]
				public void IfEmpty()
				{
					var exception = Record.Exception(() => Guard.Argument(string.Empty, nameof(IfEmpty)).Empty());
					Assert.Null(exception);
				}

				[Fact]
				public void IfNotEmpty()
				{
					var exception = Record.Exception(() => Guard.Argument("Not Empty", nameof(IfNotEmpty)).NotEmpty());
					Assert.Null(exception);
				}
			}

			public sealed class ThrowArgumentException
			{
				[Fact]
				public void IfEmpty()
				{
					Assert.Throws<ArgumentException>(() => Guard.Argument(string.Empty, nameof(IfEmpty)).NotEmpty());
				}

				[Fact]
				public void IfNotEmpty()
				{
					Assert.Throws<ArgumentException>(() => Guard.Argument("Not Empty", nameof(IfNotEmpty)).Empty());
				}
			}
		}
	}
}
