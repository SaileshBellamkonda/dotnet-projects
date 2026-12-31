// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.Server.Hosting;

// What the middleware of a server are told of a connection and its requests.
// Specification: none (GoldBull design).
internal static class SshServerMiddlewareContexts
{
	public static SshConnectionMiddlewareContext Connection(SshServerConnection server) => new()
	{
		ServerName = server.Settings.ServerName,
		RemoteEndPoint = server.RemoteEndPoint,
		LocalEndPoint = server.LocalEndPoint,
		Items = server.Items,
	};

	public static SshRequestMiddlewareContext Request(SshServerConnection server, SshAuthorizationRequest asked) => new()
	{
		ServerName = server.Settings.ServerName,
		RemoteEndPoint = server.RemoteEndPoint,
		LocalEndPoint = server.LocalEndPoint,
		Items = server.Items,
		Kind = asked.Kind,
		User = asked.User,
		Name = asked.RequestName ?? asked.ChannelType,
	};

	public static SshCommandMiddlewareContext Command(
		SshServerConnection server,
		SshAuthorizationRequest asked,
		string command,
		bool forced,
		SshTerminalRequest? terminal) => new()
		{
			ServerName = server.Settings.ServerName,
			RemoteEndPoint = server.RemoteEndPoint,
			LocalEndPoint = server.LocalEndPoint,
			Items = server.Items,
			Kind = asked.Kind,
			User = asked.User,
			Name = asked.RequestName,
			Command = command,
			Forced = forced,
			Terminal = terminal,
		};

	public static SshShellMiddlewareContext Shell(
		SshServerConnection server,
		SshAuthorizationRequest asked,
		SshTerminalRequest? terminal,
		IReadOnlyDictionary<string, string>? environment)
	{
		SshShellMiddlewareContext context = new()
		{
			ServerName = server.Settings.ServerName,
			RemoteEndPoint = server.RemoteEndPoint,
			LocalEndPoint = server.LocalEndPoint,
			Items = server.Items,
			Kind = asked.Kind,
			User = asked.User,
			Name = asked.RequestName,
			Terminal = terminal,
		};

		return environment is null
			? context
			: new SshShellMiddlewareContext
			{
				ServerName = context.ServerName,
				RemoteEndPoint = context.RemoteEndPoint,
				LocalEndPoint = context.LocalEndPoint,
				Items = context.Items,
				Kind = context.Kind,
				User = context.User,
				Name = context.Name,
				Terminal = terminal,
				Environment = environment,
			};
	}

	public static SshSubsystemMiddlewareContext Subsystem(SshServerConnection server, SshAuthorizationRequest asked, string subsystem) => new()
	{
		ServerName = server.Settings.ServerName,
		RemoteEndPoint = server.RemoteEndPoint,
		LocalEndPoint = server.LocalEndPoint,
		Items = server.Items,
		Kind = asked.Kind,
		User = asked.User,
		Name = asked.RequestName,
		SubsystemName = subsystem,
	};

	public static SshForwardingMiddlewareContext Forwarding(
		SshServerConnection server,
		SshForwardingContext context,
		SshForwardingAsk asked,
		SshForwardingKind kind) => new()
		{
			ServerName = server.Settings.ServerName,
			RemoteEndPoint = server.RemoteEndPoint,
			LocalEndPoint = server.LocalEndPoint,
			Items = server.Items,
			Kind = asked.Kind,
			User = server.User,
			Name = asked.Name,
			ForwardingKind = kind,
			Direction = context.Operation,
			Target = context.Endpoint.Address.Length == 0 ? null : context.Endpoint,
		};

	public static SshResumeMiddlewareContext Resume(SshServerConnection server, SshHeldSession session) => new()
	{
		ServerName = server.Settings.ServerName,
		RemoteEndPoint = server.RemoteEndPoint,
		LocalEndPoint = server.LocalEndPoint,
		Items = server.Items,
		Kind = SshAuthorizationKind.ChannelOpen,
		User = server.User,
		Name = SshChannelTypes.SESSION,
		Session = session,
	};

	public static SshLoginMiddlewareContext Login(SshServerConnection server, SshAuthenticatedUser user) => new()
	{
		ServerName = server.Settings.ServerName,
		RemoteEndPoint = server.RemoteEndPoint,
		LocalEndPoint = server.LocalEndPoint,
		Items = server.Items,
		Kind = SshAuthorizationKind.Login,
		User = user,
		Methods = user.Methods,
	};
}
