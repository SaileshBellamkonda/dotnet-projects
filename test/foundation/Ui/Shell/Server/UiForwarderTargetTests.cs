// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Forwarding;
using GoldBull.Ui.Shell.Server.Proxy;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The addresses a forwarded call can go to. The paths are given as the browser sent them, still percent-encoded.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiForwarderTargetTests
{
	private static readonly Uri _base = new("https://orders.test/gateway/api/");

	[Theory]
	[InlineData("/..")]
	[InlineData("/../x")]
	[InlineData("/a/../../x")]
	[InlineData("/a/./x")]
	[InlineData("/%2E%2E/x")]
	[InlineData("/%252E%252E/x")]
	[InlineData("/..%2F..%2Fx")]
	[InlineData("/a%2F..%2F..%2Fx")]
	[InlineData("/a\\..\\x")]
	[InlineData("/a%5C..%5Cx")]
	[InlineData("/..;/x")]
	[InlineData("/%2E%2E%3Bq/x")]
	[InlineData("/x%00y")]
	[InlineData("/%25252525252E")]
	[InlineData("/items/a%23/../x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APathThatCouldLeaveTheBaseAddress_IsRefused(string path)
	{
		bool built = UiForwarderTarget.TryBuild(_base, path, QueryString.Empty, out Uri? target);

		Assert.False(built, target?.AbsoluteUri);
	}

	[Theory]
	[InlineData("", "https://orders.test/gateway/api/")]
	[InlineData("/items", "https://orders.test/gateway/api/items")]
	[InlineData("/instances/a%2Fb", "https://orders.test/gateway/api/instances/a%2Fb")]
	[InlineData("/a..b/.well-known", "https://orders.test/gateway/api/a..b/.well-known")]
	[InlineData("//evil.test/x", "https://orders.test/gateway/api//evil.test/x")]
	[InlineData("/a%20b", "https://orders.test/gateway/api/a%20b")]
	[InlineData("/instances/a%252Fb", "https://orders.test/gateway/api/instances/a%252Fb")]
	[InlineData("/instances/a%2541b", "https://orders.test/gateway/api/instances/a%2541b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APathBelowTheBaseAddress_IsKept(string path, string expected)
	{
		ArgumentNullException.ThrowIfNull(path);

		bool built = UiForwarderTarget.TryBuild(_base, path, QueryString.Empty, out Uri? target);

		Assert.True(built);
		Assert.Equal(expected, target!.AbsoluteUri);
	}

	[Theory]
	[InlineData("", "/_api/orders/items/a%252Fb?x=1", "/items/a%252Fb")]
	[InlineData("", "/_api/orders/items/a%2Fb", "/items/a%2Fb")]
	[InlineData("", "/_api/orders/items/a%2541b", "/items/a%2541b")]
	[InlineData("", "/_API/Orders/items/a%20b", "/items/a%20b")]
	[InlineData("/ops", "/ops/_api/orders/items/a%252Fb", "/items/a%252Fb")]
	[InlineData("", "/_api/orders", "")]
	[InlineData("", "/_api/orders/", "/")]
	[InlineData("", "/_api/orders/../orders/x", "/../orders/x")]
	[InlineData("", "http://app.test/_api/orders/items/a%2Fb", "/items/a%2Fb")]
	[InlineData("", "http://app.test/_api/orders/items/a%252Fb?x=1", "/items/a%252Fb")]
	[InlineData("/ops", "http://app.test:8080/ops/_api/orders/items/a%2541b", "/items/a%2541b")]
	[InlineData("", "/_api/orders/items/a#frag", "/items/a%23frag")]
	[InlineData("", "/_api/orders/items/a#b%2Fc?q=1#x", "/items/a%23b%2Fc")]
	[InlineData("", "/_api/orders/items/a#/../x", "/items/a%23/../x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRemainder_IsTheRawTargetAfterTheForwardersOwnAddress(string pathBase, string rawTarget, string expected)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = new();
		context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = rawTarget;
		context.Request.PathBase = new PathString(pathBase.Length == 0 ? null : pathBase);

		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Equal(expected, remainder);
	}

	[Theory]
	[InlineData("/_api/orders/items/a#/../../x")]
	[InlineData("/_api/orders/items/a%252Fb#frag/../../x")]
	[InlineData("http://app.test/_api/orders/items/a#/../x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ADotSegmentAfterAHash_IsRead_AndThenRefused(string rawTarget)
	{
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = new();
		context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = rawTarget;

		// A server that accepts a '#' hands the target over as written; the dot segments that follow it must not be lost.
		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.False(UiForwarderTarget.TryBuild(_base, remainder, QueryString.Empty, out Uri? target), target?.AbsoluteUri);
	}

	[Theory]
	[InlineData("", "/_api/other/items")]
	[InlineData("/ops", "/_api/orders/items")]
	[InlineData("", "/_api")]
	[InlineData("", "http://app.test")]
	[InlineData("", "http://app.test/other/items")]
	[InlineData("", "*")]
	[InlineData("", "app.test:443")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARawTargetOutsideTheForwardersOwnAddress_IsNotRead(string pathBase, string rawTarget)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = new();
		context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = rawTarget;
		context.Request.PathBase = new PathString(pathBase.Length == 0 ? null : pathBase);

		Assert.False(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Empty(remainder);
	}

	[Theory]
	[InlineData("/_api/orders/items/a%2Fb", "/items/a%2Fb")]
	[InlineData("/_api/orders", "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutARawTarget_TheRemainderIsTheDecodedPathEncodedAgain(string path, string expected)
	{
		ArgumentNullException.ThrowIfNull(path);

		DefaultHttpContext context = new();
		context.Request.Path = new PathString(path);

		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Equal(expected, remainder);
	}

	[Theory]
	[InlineData("/app001", "/app001", "/_api/orders/items/a%2Fb", "/items/a%2Fb")]
	[InlineData("/app001", "/app001", "/app001/_api/orders/items/a%2Fb", "/items/a%2Fb")]
	[InlineData("/app001", "/app001", "/_api/orders/items/a%252Fb?x=1", "/items/a%252Fb")]
	[InlineData("/app001", "/app001", "http://app.test/_api/orders/items/a%2541b", "/items/a%2541b")]
	[InlineData("/app001", "/app001", "http://app.test/app001/_api/orders/items/a%2541b", "/items/a%2541b")]
	[InlineData("/app001", "/app001", "/_API/Orders", "")]
	[InlineData("/App001", "/App001", "/app001/_api/orders/x", "/x")]
	[InlineData("/outer/app001", "/outer", "/app001/_api/orders/items/x", "/items/x")]
	[InlineData("/outer/app001", "/outer", "/outer/app001/_api/orders/items/x", "/items/x")]
	[InlineData("/a/b", "/a/b", "/_api/orders/x", "/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APrefixTheProxyStripped_IsSkipped_AndAPrefixItKept_IsStillRead(string pathBase, string forwarded, string rawTarget, string expected)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(forwarded);
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = Request(pathBase, forwarded, rawTarget);

		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Equal(expected, remainder);
	}

	[Theory]
	[InlineData("/app001", "", "/_api/orders/items")]
	[InlineData("/app001", "/app001", "/other/_api/orders/items")]
	[InlineData("/app001", "/app001", "/app001/app001/_api/orders/items")]
	[InlineData("/app001", "/app001", "/app001x/_api/orders/items")]
	[InlineData("/app001", "/app001", "/_api/other/items")]
	[InlineData("/app001", "/app001", "/app001/_api/other/items")]
	[InlineData("/outer/app001", "/outer", "/_api/orders/items")]
	[InlineData("/outer/app001", "/outer", "/outer/_api/orders/items")]
	[InlineData("/outer/app001", "/outer", "/other/app001/_api/orders/items")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARawTargetThatFitsNeitherForm_IsNotRead(string pathBase, string forwarded, string rawTarget)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(forwarded);
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = Request(pathBase, forwarded, rawTarget);

		Assert.False(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Empty(remainder);
	}

	[Theory]
	[InlineData("/outer/inner/_api/orders/items")]
	[InlineData("/outer/_api/orders/items")]
	[InlineData("/inner/outer/_api/orders/items")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHeaderThatHoldsTwoPrefixes_IsRefusedForARawTargetThatNamesTheOuterOne(string rawTarget)
	{
		ArgumentNullException.ThrowIfNull(rawTarget);

		// One hop is read, so a header of two prefixes leaves the last one as the path base: whatever else a raw target holds of
		// the chain is not accounted for, and the forwarder answers 400 rather than guess what the outer proxy stripped.
		DefaultHttpContext context = Request("/inner", "/inner", rawTarget);

		Assert.False(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out _));
	}

	[Theory]
	[InlineData("/app001/_api/orders/items/a%2F..%2F..%2Fx")]
	[InlineData("/_api/orders/items/..%2F..%2Fx")]
	[InlineData("/_api/orders/%2E%2E/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AStrippedPrefix_DoesNotRelaxTheRefusalsOfTheBuiltAddress(string rawTarget)
	{
		ArgumentNullException.ThrowIfNull(rawTarget);

		DefaultHttpContext context = Request("/app001", "/app001", rawTarget);

		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.False(UiForwarderTarget.TryBuild(_base, remainder, QueryString.Empty, out Uri? target), target?.AbsoluteUri);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutARawTarget_ARecordedPrefixChangesNothing()
	{
		DefaultHttpContext context = new();
		context.Request.PathBase = "/app001";
		context.Request.Path = "/_api/orders/items/a%2Fb";
		context.Features.Set(UiForwardedPrefix.Of("/app001"));

		Assert.True(UiForwarderTarget.TryReadRemainder(context.Request, "/_api/orders", out string remainder));
		Assert.Equal("/items/a%2Fb", remainder);
	}

	private static DefaultHttpContext Request(string pathBase, string forwarded, string rawTarget)
	{
		DefaultHttpContext context = new();
		context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = rawTarget;
		context.Request.PathBase = new PathString(pathBase);

		if (forwarded.Length > 0)
		{
			context.Features.Set(UiForwardedPrefix.Of(forwarded));
		}

		return context;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheQuery_IsKept()
	{
		Assert.True(UiForwarderTarget.TryBuild(_base, "/items", new QueryString("?prefix=a%26b&take=10"), out Uri? target));
		Assert.Equal("https://orders.test/gateway/api/items?prefix=a%26b&take=10", target.AbsoluteUri);
	}
}
