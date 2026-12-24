// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// What every server verb does: it records the change for the feature catalog and then changes what is registered.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4250 section 4.6.1, for the form of a method name.
/// </para>
/// </remarks>
internal static class SshServerVerbs
{
	/// <summary>The owner of what the server library itself puts in force.</summary>
	public const string OWNER = "GoldBull.Ssh.Server";

	/// <summary>The key of an item that is the one set of settings of its seam.</summary>
	public const string OPTIONS_KEY = "options";

	public static ISshServerBuilder Use<T>(ISshServerBuilder builder, string owner, string seam, T item)
		where T : class
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(item);

		string key = item.GetType().FullName ?? item.GetType().Name;
		Select(builder, owner, seam, key);
		Setup(builder).Register(builder.Services, builder.Name, seam, key, item);

		return builder;
	}

	public static ISshServerBuilder UseFactory<T>(ISshServerBuilder builder, string owner, string seam, string name, Func<IServiceProvider, T> factory)
		where T : class
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		Select(builder, owner, seam, name);
		Setup(builder).Register(builder.Services, builder.Name, seam, name, factory);

		return builder;
	}

	public static ISshServerBuilder Add<T>(ISshServerBuilder builder, string owner, string seam, string key, T item)
		where T : class
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(item);

		if (SshFeatureOperations.Add(builder, owner, seam, key, SshFeatureScope.Builder, item))
		{
			Setup(builder).Register(builder.Services, builder.Name, seam, key, item);
		}

		return builder;
	}

	public static ISshServerBuilder AddFactory<T>(ISshServerBuilder builder, string owner, string seam, string name, Func<IServiceProvider, T> factory)
		where T : class
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		if (SshFeatureOperations.Add(builder, owner, seam, name, SshFeatureScope.Builder, factory))
		{
			Setup(builder).Register(builder.Services, builder.Name, seam, name, factory);
		}

		return builder;
	}

	public static ISshServerBuilder Remove(ISshServerBuilder builder, string owner, string seam, string name)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (SshFeatureOperations.Remove(builder, owner, seam, name, SshFeatureScope.Builder))
		{
			Setup(builder).Withdraw(builder.Services, builder.Name, seam, name);
		}

		return builder;
	}

	public static ISshServerBuilder Update<TOptions>(ISshServerBuilder builder, string owner, string seam, Action<TOptions> update)
		where TOptions : class
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(update);

		if (SshFeatureOperations.Update(builder, owner, seam, OPTIONS_KEY, SshFeatureScope.Builder))
		{
			_ = builder.Services.Configure(builder.Name ?? Options.DefaultName, update);
		}

		return builder;
	}

	/// <summary>Gets a value that says whether a name can be that of an authentication method (RFC 4250 section 4.6.1).</summary>
	public static bool IsMethodName(string? name) =>
		name is { Length: > 0 and <= 64 }
		&& name != "none"
		&& !name.Any(static character => character is <= ' ' or > '~' or ',')
		&& name.Split('@') is [_] or [{ Length: > 0 }, { Length: > 0 }];

	private static void Select(ISshServerBuilder builder, string owner, string seam, string key)
	{
		SshFeatureOperations.Select(builder, owner, seam, key, SshFeatureScope.Builder);
		Setup(builder).Withdraw(builder.Services, builder.Name, seam, null);
	}

	private static SshServerSetup Setup(ISshServerBuilder builder) => SshServerSetup.ForWriting(builder.Services);

	private static void Check(ISshServerBuilder builder, string owner)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
	}
}
