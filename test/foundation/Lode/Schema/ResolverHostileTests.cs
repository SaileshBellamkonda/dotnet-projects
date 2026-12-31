// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests what a resolver connects to. The real handler runs, with a fake lookup and a fake opening of connections.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResolverHostileTests
{
	private const string ADDRESS = "https://schemas.example.com/o.lode";

	/// <summary>A name that resolves to a local address is blocked, also when only one of its addresses is local.</summary>
	/// <param name="answer">The addresses of the lookup, separated by blanks.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-013")]
	[InlineData("10.0.0.1")]
	[InlineData("93.184.215.14 127.0.0.1")]
	[InlineData("::ffff:192.168.0.1")]
	[InlineData("169.254.169.254")]
	public async Task ResolveAsync_ShouldBlockANameOfALocalAddress(string answer)
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], (_, _) => ValueTask.FromResult(answer.Split(' ').Select(IPAddress.Parse).ToArray())),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Empty(opened);
	}

	/// <summary>A name that answers another address at the time of the connection is checked again.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-013")]
	public async Task ResolveAsync_ShouldCheckTheAddressThatIsConnected()
	{
		List<IPEndPoint> opened = [];
		int lookups = 0;
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(++lookups == 1 ? Web.PUBLIC : "127.0.0.1") })),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Equal(2, lookups);
		Assert.Empty(opened);
	}

	/// <summary>The connection goes to the address that was checked, on the port of the reference.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-013")]
	public async Task ResolveAsync_ShouldConnectToTheCheckedAddress()
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], static (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(Web.PUBLIC) })),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "https://schemas.example.com:8443/o.lode").ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
		Assert.Equal(new IPEndPoint(IPAddress.Parse(Web.PUBLIC), 8443), Assert.Single(opened));
	}

	/// <summary>A lookup that fails or finds nothing is not found.</summary>
	/// <param name="fails">Whether the lookup throws.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-013")]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveAsync_ShouldNotFindAHostWithoutAnAddress(bool fails)
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], (_, _) => fails ? throw new SocketException() : ValueTask.FromResult(Array.Empty<IPAddress>())),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
		Assert.Empty(opened);
	}

	/// <summary>A public address is connected.</summary>
	/// <param name="address">The address.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-012")]
	[InlineData("8.8.8.8")]
	[InlineData("100.128.0.1")]
	[InlineData("172.32.0.1")]
	[InlineData("192.0.1.1")]
	[InlineData("2606:4700::1111")]
	public async Task ResolveAsync_ShouldConnectToAPublicAddress(string address)
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(address) })),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.NotFound, result.Status);
		Assert.Equal(IPAddress.Parse(address), Assert.Single(opened).Address);
	}

	/// <summary>A range that no program reaches on the public internet is blocked.</summary>
	/// <param name="address">The address.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-013")]
	[InlineData("192.0.2.1")]
	[InlineData("198.18.0.1")]
	[InlineData("198.51.100.7")]
	[InlineData("203.0.113.7")]
	[InlineData("240.0.0.1")]
	[InlineData("::127.0.0.1")]
	[InlineData("2001::1")]
	[InlineData("2001:db8::1")]
	[InlineData("3fff::1")]
	[InlineData("fec0::1")]
	public async Task ResolveAsync_ShouldBlockAReservedRange(string address)
	{
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options([Web.HOST], (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(address) })),
			null,
			Refuse(opened));

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, ADDRESS).ConfigureAwait(true);

		Assert.Equal(LodeSchemaResolveStatus.Blocked, result.Status);
		Assert.Empty(opened);
	}

	/// <summary>The connection of a redirect is checked like the first one.</summary>
	/// <param name="second">The address that the name has when the redirect is followed.</param>
	/// <param name="expected">The status.</param>
	/// <param name="connections">The connections that are opened.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-015")]
	[InlineData("127.0.0.1", LodeSchemaResolveStatus.Loaded, 2)]
	[InlineData("10.0.0.1", LodeSchemaResolveStatus.Blocked, 1)]
	public async Task ResolveAsync_ShouldCheckTheConnectionOfARedirect(string second, LodeSchemaResolveStatus expected, int connections)
	{
		const string MOVED = "HTTP/1.1 302 Found\r\nLocation: /next.lode\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
		const string FOUND = "HTTP/1.1 200 OK\r\nContent-Type: application/x+lode\r\nContent-Length: 11\r\nConnection: close\r\n\r\ntype T: int";
		int lookups = 0;
		List<IPEndPoint> opened = [];
		using HttpSchemaResolver resolver = new(
			Web.Options(["localhost", "127.0.0.1"], (_, _) => ValueTask.FromResult(new[] { IPAddress.Parse(++lookups < 3 ? "127.0.0.1" : second) }), loopbackHttp: true),
			null,
			(endPoint, _) =>
			{
				opened.Add(endPoint);
				return ValueTask.FromResult<Stream>(new ScriptedStream(opened.Count == 1 ? MOVED : FOUND));
			});

		LodeSchemaResolveResult result = await Web.AskAsync(resolver, "http://localhost/o.lode").ConfigureAwait(true);

		Assert.Equal(expected, result.Status);
		Assert.Equal(connections, opened.Count);
	}

	private static Func<IPEndPoint, CancellationToken, ValueTask<Stream>> Refuse(List<IPEndPoint> opened)
		=> (endPoint, _) =>
		{
			opened.Add(endPoint);
			throw new SocketException((int)SocketError.ConnectionRefused);
		};
}
