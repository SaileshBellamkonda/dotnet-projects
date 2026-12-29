// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Registry;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The options whose validation at start is the start-up check. They hold nothing.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The options factory makes it.")]
internal sealed class SshStartupOptions;

/// <summary>
/// Stops the host at start while something is wrong with its features, and names every mistake at once.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 sections 6 and 7; RFC 4253 sections 6.3 and 7.1; RFC 4254 sections 6.1, 6.3.2 and 7.2;
/// RFC 9987 section 9.9.
/// </para>
/// </remarks>
internal sealed class SshStartupCheck(SshFeatureSetup setup, IServiceProvider provider) : IValidateOptions<SshStartupOptions>
{
	// The message numbers a key exchange method may use for its own messages (RFC 4251 section 7).
	private const byte FIRST_METHOD_MESSAGE = 30;

	private const byte LAST_METHOD_MESSAGE = 49;

	// The channel types IANA lists (RFC 4254 sections 6.1, 6.3.2 and 7.2; RFC 9987 section 9.9). Any other is private.
	private static readonly FrozenSet<string> _listedChannelTypes = FrozenSet.Create(
		StringComparer.Ordinal,
		"session",
		"x11",
		"forwarded-tcpip",
		"direct-tcpip",
		"agent-connect");

	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, SshStartupOptions options)
	{
		List<string> failures = [];

		// The items are looked at first, because making them runs the factories, which can record findings.
		foreach (string? builderName in setup.Names)
		{
			CheckItems(builderName, failures);
		}

		failures.AddRange(setup.ResolveFactories(provider).Select(static problem => $"SSH feature problem on the seam '{problem.Seam}': {problem.Text}"));

		failures.InsertRange(0, setup.Log.OpenProblems.Select(static problem => Message(problem.Seam, problem.Key, problem.Text)));
		failures.AddRange(setup.Log.Unmet().Select(static need => Message(need.Seam, need.Key, "The item is required and is not in force. Call the verb of the package that supplies it.")));

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures.Distinct(StringComparer.Ordinal));
	}

	private static string Message(string seam, string key, string text) => $"SSH feature problem on the seam '{seam}' (key '{key}'): {text}";

	private void CheckItems(string? builderName, List<string> failures)
	{
		ISshRegistry registry = builderName is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(builderName);

		CheckCategory(builderName, SshFeatureSeams.KEY_EXCHANGE, registry.KeyExchanges, static item => item.Name, failures);
		CheckCategory(builderName, SshFeatureSeams.PUBLIC_KEY_ALGORITHM, registry.PublicKeyAlgorithms, static item => item.Name, failures);
		CheckCategory(builderName, SshFeatureSeams.CIPHER, registry.Ciphers, static item => item.Name, failures);
		CheckCategory(builderName, SshFeatureSeams.MAC, registry.Macs, static item => item.Name, failures);
		CheckCategory(builderName, SshFeatureSeams.COMPRESSION, registry.Compressions, static item => item.Name, failures);
		CheckNames(SshRegistryComposer.Items<ISshKeyType>(provider, builderName), SshFeatureSeams.KEY_TYPE, static item => item.Name, failures);

		if (registry.Restriction is ISshRestriction restriction)
		{
			CheckAllowed<ISshKeyExchangeAlgorithm>(builderName, SshFeatureSeams.KEY_EXCHANGE, restriction, restriction.Narrow, static item => item.Name, failures);
			CheckAllowed<ISshPublicKeyAlgorithm>(builderName, SshFeatureSeams.PUBLIC_KEY_ALGORITHM, restriction, restriction.Narrow, static item => item.Name, failures);
			CheckAllowed<ISshCipherAlgorithm>(builderName, SshFeatureSeams.CIPHER, restriction, restriction.Narrow, static item => item.Name, failures);
			CheckAllowed<ISshMacAlgorithm>(builderName, SshFeatureSeams.MAC, restriction, restriction.Narrow, static item => item.Name, failures);
			CheckAllowed<ISshCompressionAlgorithm>(builderName, SshFeatureSeams.COMPRESSION, restriction, restriction.Narrow, static item => item.Name, failures);
			CheckAllowed<ISshKeyType>(builderName, SshFeatureSeams.KEY_TYPE, restriction, restriction.Narrow, static item => item.Name, failures);
		}

		foreach (ISshKeyExchangeAlgorithm method in registry.KeyExchanges)
		{
			// Only a method that proves the server itself can do without a host key.
			if (method.RequiredHostKeyCapabilities == SshHostKeyCapabilities.None && method.ServerProof != SshServerProof.Method)
			{
				failures.Add(Message(SshFeatureSeams.KEY_EXCHANGE, method.Name, "The method states no need of the host key."));
			}

			if (method.Messages.Count == 0 || method.Messages.Any(static message => message.Number is < FIRST_METHOD_MESSAGE or > LAST_METHOD_MESSAGE))
			{
				failures.Add(Message(SshFeatureSeams.KEY_EXCHANGE, method.Name, "The method must declare its messages, with numbers from 30 to 49."));
			}
		}

		foreach (ISshPublicKeyAlgorithm algorithm in registry.PublicKeyAlgorithms)
		{
			if (algorithm.Capabilities == SshHostKeyCapabilities.None)
			{
				failures.Add(Message(SshFeatureSeams.PUBLIC_KEY_ALGORITHM, algorithm.Name, "The algorithm declares neither signing nor encryption."));
			}

			if (!registry.KeyTypes.TryGet(algorithm.KeyType, out _))
			{
				failures.Add(Message(SshFeatureSeams.PUBLIC_KEY_ALGORITHM, algorithm.Name, $"The key type '{algorithm.KeyType}' of the algorithm is not registered."));
			}
		}

		foreach (ISshCipherAlgorithm cipher in registry.Ciphers)
		{
			if (cipher.KeyLength <= 0 || cipher.BlockSize <= 0 || (cipher.MacMode != SshCipherMacMode.Separate && cipher.TagLength <= 0))
			{
				failures.Add(Message(SshFeatureSeams.CIPHER, cipher.Name, "The cipher must declare its key length and block size, and its tag length when it authenticates by itself."));
			}

			if (cipher.MacMode == SshCipherMacMode.Separate && registry.Macs.Count == 0)
			{
				failures.Add(Message(SshFeatureSeams.CIPHER, cipher.Name, "The cipher needs a MAC, and no MAC is registered."));
			}
		}

		CheckConnectors(builderName, failures);
		CheckChannelTypes(builderName, failures);
	}

	private static bool IsChannelType(string type) =>
		_listedChannelTypes.Contains(type) || (SshNames.IsValid(type) && type.Contains('@', StringComparison.Ordinal));

	// A channel is opened under these names, by a handler's own or by those a forwarding protocol brings.
	private void CheckChannelTypes(string? builderName, List<string> failures)
	{
		const string RULE = "is not one IANA lists, so it has to be name@domain.";

		foreach (SshBuilderRole side in (SshBuilderRole[])[SshBuilderRole.Client, SshBuilderRole.Server])
		{
			foreach (string type in provider.GetSshHandlers<ISshChannelHandler>(builderName, side).Select(static handler => handler.ChannelType))
			{
				if (!IsChannelType(type))
				{
					failures.Add(Message(SshFeatureSeams.CHANNEL_HANDLER, type, $"The channel type {RULE}"));
				}
			}

			foreach (ISshForwardingProtocol protocol in provider.GetSshHandlers<ISshForwardingProtocol>(builderName, side))
			{
				foreach (string type in (string[])[protocol.DirectChannelType, protocol.ForwardedChannelType])
				{
					if (!IsChannelType(type))
					{
						failures.Add(Message(SshFeatureSeams.FORWARDING_PROTOCOL, protocol.Name, $"The channel type '{type}' {RULE}"));
					}
				}
			}
		}
	}

	// An item registered without a verb passed no check, and the registry leaves out what it cannot hold.
	private void CheckCategory<T>(string? builderName, string seam, ISshRegistryList<T> list, Func<T, string> nameOf, List<string> failures)
		where T : class
	{
		CheckNames(SshRegistryComposer.Items<T>(provider, builderName), seam, nameOf, failures);

		// A profile can leave no MAC where every cipher brings its own.
		bool needless = seam == SshFeatureSeams.MAC && IsRestrictedToOwnMacs(builderName);

		if (list.Count == 0 && !needless && setup.Log.Held(seam, builderName))
		{
			failures.Add($"SSH feature problem on the seam '{seam}': every algorithm of it was removed, and an empty list cannot be sent.");
		}
	}

	private bool IsRestrictedToOwnMacs(string? builderName)
	{
		ISshRegistry registry = builderName is null ? provider.GetRequiredService<ISshRegistry>() : provider.GetRequiredKeyedService<ISshRegistry>(builderName);

		return registry.Restriction is not null && registry.Ciphers.Count > 0
			&& registry.Ciphers.All(static cipher => cipher.MacMode != SshCipherMacMode.Separate);
	}

	// What the libraries registered is left out without a word; what was added to them has to be taken out.
	private void CheckAllowed<T>(
		string? builderName,
		string seam,
		ISshRestriction restriction,
		Func<T, T?> narrow,
		Func<T, string> nameOf,
		List<string> failures)
		where T : class
	{
		foreach (T item in SshRegistryComposer.Items<T>(provider, builderName))
		{
			string name = nameOf(item);
			SshFeatureRecord added = new(seam, name, SshFeatureAction.Added, SshFeatureScope.Builder, builderName, SshBuiltIns.OWNER);

			if (narrow(item) is null && setup.Log.InForce(added)?.Owner != SshBuiltIns.OWNER)
			{
				failures.Add(Message(seam, name, $"The profile '{restriction.Name}' does not allow it. Remove it."));
			}
		}
	}

	private static void CheckNames<T>(IEnumerable<T> items, string seam, Func<T, string> nameOf, List<string> failures)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (string name in items.Select(nameOf))
		{
			if (!SshNames.IsValid(name))
			{
				failures.Add(Message(seam, name, "The name is not a valid name."));
			}
			else if (!seen.Add(name))
			{
				failures.Add(Message(seam, name, "Two items are registered under this name."));
			}
		}
	}

	// A connector is of use when a side that reads it reads its protocol too.
	private void CheckConnectors(string? builderName, List<string> failures)
	{
		HashSet<ISshForwardingConnector> all = [];
		HashSet<ISshForwardingConnector> used = [];

		foreach (SshBuilderRole side in (SshBuilderRole[])[SshBuilderRole.Client, SshBuilderRole.Server])
		{
			HashSet<string> protocols = new(
				provider.GetSshHandlers<ISshForwardingProtocol>(builderName, side).Select(static protocol => protocol.Name),
				StringComparer.Ordinal);

			foreach (ISshForwardingConnector connector in provider.GetSshHandlers<ISshForwardingConnector>(builderName, side))
			{
				all.Add(connector);

				if (protocols.Contains(connector.ProtocolName))
				{
					used.Add(connector);
				}
			}
		}

		foreach (ISshForwardingConnector connector in all.Except(used))
		{
			failures.Add(Message(SshFeatureSeams.FORWARDING_CONNECTOR, connector.ProtocolName, "No forwarding protocol of this name is registered, so nothing would use the connector."));
		}
	}
}
