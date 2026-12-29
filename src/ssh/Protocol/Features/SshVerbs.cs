// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Registry;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The steps every verb of the libraries takes: check the arguments, record in the feature log and register.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshVerbs
{
	private const string BLANK = "(blank)";

	/// <summary>Adds an item to a seam that holds several.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="item">The item.</param>
	/// <param name="wireNames">The names of the item that SSH carries.</param>
	public static void Add<T>(ISshFeatureBuilder builder, string owner, string seam, string? key, T item, params ReadOnlySpan<string?> wireNames)
		where T : class
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(item);

		if (IsNamed(builder, owner, seam, key, wireNames) && SshFeatureOperations.Add(builder, owner, seam, key!, SshFeatureScope.Builder, item))
		{
			SshBuilderRole role = SshFeatureRoles.Of(builder, seam);
			Setup(builder).Register(builder.Services, seam, key!, builder.Name, SshService.Of(SshFeatureRoles.ServiceKey(builder.Name, role), item), role);
		}
	}

	/// <summary>Adds an item that a factory makes.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="factory">The factory.</param>
	/// <param name="keyOf">Gives the key of what the factory made, or <see langword="null"/> when an item has no name.</param>
	/// <param name="wireNames">The names of the item that SSH carries.</param>
	public static void AddFactory<T>(
		ISshFeatureBuilder builder,
		string owner,
		string seam,
		string key,
		Func<IServiceProvider, T> factory,
		Func<T, string>? keyOf,
		params ReadOnlySpan<string?> wireNames)
		where T : class
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(factory);

		if (IsNamed(builder, owner, seam, key, wireNames) && SshFeatureOperations.Add(builder, owner, seam, key, SshFeatureScope.Builder, factory))
		{
			SshBuilderRole role = SshFeatureRoles.Of(builder, seam);
			SshService service = SshService.Of(SshFeatureRoles.ServiceKey(builder.Name, role), factory, NameCheck(builder, owner, seam, key, keyOf));
			Setup(builder).Register(builder.Services, seam, key, builder.Name, service, role);
		}
	}

	/// <summary>Takes an item out.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	public static void Remove(ISshFeatureBuilder builder, string owner, string seam, string key)
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		if (SshFeatureOperations.Remove(builder, owner, seam, key, SshFeatureScope.Builder))
		{
			Setup(builder).Withdraw(builder.Services, seam, key, builder.Name, SshFeatureRoles.Of(builder, seam));
		}
	}

	/// <summary>Selects the one implementation of an exclusive seam.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="item">The implementation.</param>
	/// <param name="scope">What the selection belongs to.</param>
	public static void Use<T>(ISshFeatureBuilder builder, string owner, string seam, T item, SshFeatureScope scope = SshFeatureScope.Builder)
		where T : class
	{
		Check(builder, owner);
		ArgumentNullException.ThrowIfNull(item);

		Type type = item.GetType();
		Select(builder, owner, seam, type.FullName ?? type.Name, scope, SshService.Of(Domain(builder, scope), item));
	}

	/// <summary>Selects an implementation that a factory makes.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="owner">The package.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="name">The key of the selection.</param>
	/// <param name="factory">The factory.</param>
	/// <param name="scope">What the selection belongs to.</param>
	public static void UseFactory<T>(ISshFeatureBuilder builder, string owner, string seam, string name, Func<IServiceProvider, T> factory, SshFeatureScope scope = SshFeatureScope.Builder)
		where T : class
	{
		Check(builder, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(factory);

		Select(builder, owner, seam, name, scope, SshService.Of<T>(Domain(builder, scope), factory, static _ => { }));
	}

	private static void Check(ISshFeatureBuilder builder, string owner)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
	}

	private static SshFeatureSetup Setup(ISshFeatureBuilder builder) => SshFeatureSetup.ForWriting(builder.Services);

	private static string? Domain(ISshFeatureBuilder builder, SshFeatureScope scope) => scope == SshFeatureScope.Container ? null : builder.Name;

	private static void Select(ISshFeatureBuilder builder, string owner, string seam, string key, SshFeatureScope scope, SshService service)
	{
		SshFeatureOperations.Select(builder, owner, seam, key, scope);

		SshFeatureSetup setup = Setup(builder);
		setup.Withdraw(builder.Services, seam, null, Domain(builder, scope));
		setup.Register(builder.Services, seam, key, Domain(builder, scope), service);
	}

	// An item without a usable name is not registered: nothing could ask for it, and SSH could not carry it.
	private static bool IsNamed(ISshFeatureBuilder builder, string owner, string seam, string? key, ReadOnlySpan<string?> wireNames)
	{
		bool valid = !string.IsNullOrWhiteSpace(key);

		foreach (string? name in wireNames)
		{
			valid &= SshNames.IsValid(name);
		}

		if (!valid)
		{
			_ = builder.RecordFinding(
				seam,
				string.IsNullOrWhiteSpace(key) ? BLANK : key,
				SshFeatureSeverity.Problem,
				"The name is not a valid name: 1 to 64 printable US-ASCII characters without space or comma, with at most one '@' between two parts.",
				owner);
		}

		return valid;
	}

	private static Action<T> NameCheck<T>(ISshFeatureBuilder builder, string owner, string seam, string key, Func<T, string>? keyOf)
	{
		SshFeatureLog log = Setup(builder).Log;
		string? domain = builder.Name;

		return item =>
		{
			if (keyOf is not null && keyOf(item) != key)
			{
				log.Add(new SshFeatureFinding(seam, key, domain, SshFeatureSeverity.Problem, "The factory made an item with another name than it was added under.", owner));
			}
		};
	}
}
