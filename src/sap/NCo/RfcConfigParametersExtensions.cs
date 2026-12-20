// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods for working with <see cref="RfcConfigParameters"/> in the context of SAP NCo configuration.
/// </summary>
/// <remarks>
/// This class contains extension methods that facilitate the conversion of common data structures, such as dictionaries or enumerables of key-value pairs, into <see cref="RfcConfigParameters"/> instances, which are used for configuring SAP NCo connections.
/// </remarks>
/// <example>
/// <code>
/// var config = new Dictionary&lt;string, string&gt;
/// {
///     { "ASHOST", "my.sap.server" },
///     { "SYSNR", "00" },
///     { "CLIENT", "100" },
///     { "USER", "myuser" },
///     { "PASSWD", "mypassword" }
/// };
/// RfcConfigParameters rfcConfig = config.ToRfcConfigParameters();
/// </code>
/// </example>
public static class RfcConfigParametersExtensions
{
	/// <summary>
	/// Converts an enumerable of key-value pairs to an <see cref="RfcConfigParameters"/> instance.
	/// <para>
	/// This method iterates through the provided key-value pairs and adds them to a new <see cref="RfcConfigParameters"/> object. If any of the keys correspond to password parameters (e.g., "PASSWD", "REPOSITORY_PASSWORD", "PROXY_PASSWORD"), the method attempts to decode the value from Base64 encoding before adding it to the configuration. If the value is not valid Base64, it is added as-is. A pair whose value is <see langword="null"/> is skipped, which leaves the parameter unset.
	/// </para>
	/// <para>
	/// The <c>B64:</c> prefix is obfuscation, not protection: anyone who reads the configuration can decode it. Keep passwords in a secret store.
	/// </para>
	/// </summary>
	/// <param name="config">The configuration key-value pairs.</param>
	/// <returns>An <see cref="RfcConfigParameters"/> object populated with the provided configuration.</returns>
	/// <exception cref="ArgumentNullException">Thrown if <paramref name="config"/> is null.</exception>
	public static RfcConfigParameters ToRfcConfigParameters(this IEnumerable<KeyValuePair<string, string>> config)
	{
		ArgumentNullException.ThrowIfNull(config);

		RfcConfigParameters rfcConfigParameters = [];
		foreach (KeyValuePair<string, string> kv in config)
		{
			// NCo treats an absent parameter as unset, and configuration binding can produce a null value.
			if (kv.Value is null)
			{
				continue;
			}

			if (kv.Key is RfcConfigParameters.Password or RfcConfigParameters.RepositoryPassword or RfcConfigParameters.ProxyPassword
				&& kv.Value.StartsWith("B64:", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					rfcConfigParameters.Add(kv.Key, Encoding.UTF8.GetString(Convert.FromBase64String(kv.Value[4..])));
				}
				catch (FormatException)
				{
					rfcConfigParameters.Add(kv.Key, kv.Value);
				}
			}
			else
			{
				rfcConfigParameters.Add(kv.Key, kv.Value);
			}
		}

		return rfcConfigParameters;
	}
}
