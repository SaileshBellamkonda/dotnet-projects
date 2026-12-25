// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>The <c>gssapi-keyex</c> method (RFC 4462 section 4).</summary>
public sealed partial class GssapiTests
{
	[Fact]
	[Trait("Case", "TC-GSSAPI-034")]
	public async Task KeyEx_AfterAGssKeyExchange_Succeeds()
	{
		using SshGssKeyExchangeState clientState = Established(server: false);
		using SshGssKeyExchangeState serverState = Established(server: true);

		Linked linked = await MethodLink.RunAsync(
			new SshGssapiKeyExClientMethod(),
			new SshGssapiKeyExServerMethod(new MapperDouble()),
			Token,
			clientState: clientState,
			serverState: serverState);

		Assert.Equal(SshServerAuthenticationDecision.Accepted, linked.Result.Decision);
		Assert.Equal(GssContextDouble.Code(MethodContext.CoveredBytes("gssapi-keyex")), ReadString(Assert.Single(linked.FromClient)));
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-035")]
	public async Task KeyEx_AfterAnotherKeyExchange_IsRefused()
	{
		SshGssapiKeyExServerMethod method = new(new MapperDouble());
		ServerContext context = new(method.Messages)
		{
			RequestFields = Data(GssContextDouble.Code(MethodContext.CoveredBytes("gssapi-keyex"))).ToArray(),
		};

		(SshServerAuthenticationResult result, _) = await ServeAsync(method, context);

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-036")]
	public async Task KeyEx_WithAWrongMic_IsRefused()
	{
		using SshGssKeyExchangeState state = Established(server: true);
		byte[] mic = GssContextDouble.Code(MethodContext.CoveredBytes("gssapi-keyex"));
		mic[^1] ^= 1;
		SshGssapiKeyExServerMethod method = new(new MapperDouble());
		ServerContext context = new(method.Messages) { KeyExchangeState = state, RequestFields = Data(mic).ToArray() };

		(SshServerAuthenticationResult result, _) = await ServeAsync(method, context);

		Assert.Equal(SshServerAuthenticationDecision.Rejected, result.Decision);
	}

	[Fact]
	[Trait("Case", "TC-GSSAPI-037")]
	public async Task KeyEx_WhenTheFirstExchangeKeptNoContext_IsNotSent()
	{
		SshGssapiKeyExClientMethod method = new();
		// The libraries give a method the state of the first exchange only; a later GSS exchange leaves it empty.
		ClientContext context = new(method.Messages);

		await method.AuthenticateAsync(context, Token);

		Assert.Empty(context.Sent);
	}

	/// <summary>Makes the state of a key exchange whose context of one round is complete.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The state owns the context.")]
	private static SshGssKeyExchangeState Established(bool server)
	{
		GssContextDouble context = new(server, new GssScript { Rounds = 1 });

		if (server)
		{
			context.ProcessToken("c1"u8);
		}
		else
		{
			context.ProcessToken([]);
			context.ProcessToken("s1"u8);
		}

		return new SshGssKeyExchangeState(context);
	}
}
