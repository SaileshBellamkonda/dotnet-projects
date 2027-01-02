// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.LogMgmt.Samples.Database;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt.IngestService;

/// <summary>The API keys, each of one application. Only their hashes are kept.</summary>
internal sealed class ApiKeys
{
	/// <summary>The setting that holds the keys: a key for each application id below it.</summary>
	public const string SECTION = "Sample:ApiKeys";

	private const string DEVELOPMENT_APPLICATION = "11111111-2222-3333-4444-555555555555";

	private readonly List<(byte[] Hash, Guid Application)> _keys;

	private ApiKeys(List<(byte[] Hash, Guid Application)> keys) => _keys = keys;

	/// <summary>Reads the keys, and makes one for a developer who configured none and listens to this machine only.</summary>
	/// <param name="configuration">The settings.</param>
	/// <param name="environment">The host environment.</param>
	/// <param name="output">Where a made key is shown.</param>
	/// <returns>The keys.</returns>
	/// <exception cref="SampleStartupException">There is no key and none may be made, or a setting is not usable.</exception>
	public static ApiKeys Read(IConfiguration configuration, IHostEnvironment environment, TextWriter output)
	{
		List<(byte[], Guid)> keys = [];
		foreach (IConfigurationSection setting in configuration.GetSection(SECTION).GetChildren())
		{
			if (!Guid.TryParse(setting.Key, out Guid application) || application == Guid.Empty || string.IsNullOrWhiteSpace(setting.Value))
			{
				throw new SampleStartupException($"Each setting below {SECTION} names an application id and holds its key.");
			}

			keys.Add((Hash(setting.Value), application));
		}

		if (keys.Count > 0)
		{
			return new ApiKeys(keys);
		}

		if (!environment.IsDevelopment())
		{
			throw new SampleStartupException(
				$"No API key is configured. Set {SECTION}:<application id> to a secret, or start with --environment Development on this machine.");
		}

		if (!SampleAddresses.AreLoopback(configuration["urls"]))
		{
			throw new SampleStartupException($"A made key is for loopback addresses only. Configure {SECTION} to listen elsewhere.");
		}

		string key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
		output.WriteLine($"Development key of application {DEVELOPMENT_APPLICATION}: {key}");

		return new ApiKeys([(Hash(key), Guid.Parse(DEVELOPMENT_APPLICATION))]);
	}

	/// <summary>Finds the application of a key, in a time that does not depend on how near a guess is.</summary>
	/// <param name="key">The key that a caller showed.</param>
	/// <returns>The application id, or <see langword="null"/> for an unknown key.</returns>
	public Guid? ApplicationOf(string key)
	{
		byte[] hash = Hash(key);
		Guid? found = null;
		foreach ((byte[] known, Guid application) in _keys)
		{
			if (CryptographicOperations.FixedTimeEquals(known, hash))
			{
				found = application;
			}
		}

		return found;
	}

	private static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
