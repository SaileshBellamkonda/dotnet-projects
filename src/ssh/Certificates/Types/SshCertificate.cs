// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Unicode;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// A parsed certificate.
/// </summary>
/// <remarks>
/// <para>
/// Parsing checks the form only: the fields and their order, the sizes and key values, sorted and unique options, and
/// the shape of the known option values. Nothing here says that the certificate is valid or trusted: the verifiers
/// decide that.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.1 and 2.2.
/// </para>
/// </remarks>
public sealed class SshCertificate
{
	internal const string FORCE_COMMAND = "force-command";
	internal const string SOURCE_ADDRESS = "source-address";
	internal const string VERIFY_REQUIRED = "verify-required";

	// Gap EXP-G25.
	private const int MINIMUM_NONCE_LENGTH = 16;

	private readonly ReadOnlyMemory<byte> _principals;
	private readonly ReadOnlyMemory<byte> _criticalOptions;
	private readonly ReadOnlyMemory<byte> _extensions;
	private IReadOnlyList<string>? _principalList;
	private IReadOnlyList<SshCertificateOption>? _criticalList;
	private IReadOnlyList<SshCertificateOption>? _extensionList;

	private SshCertificate(ReadOnlyMemory<byte> blob, SshCertificateLimits limits)
	{
		SshDataReader reader = new(blob.Span);
		string type = reader.ReadName();

		if (!SshCertificateFormat.TryGet(type, out SshCertificateFormat? format))
		{
			throw new SshKeyException("The blob is not a certificate of a supported type.") { Failure = SshKeyFailure.Unsupported };
		}

		Format = format;
		PublicKey = new SshPublicKey { KeyType = format.Name, Blob = blob };
		Nonce = Field(blob, ref reader);

		if (Nonce.Length < MINIMUM_NONCE_LENGTH)
		{
			throw Malformed("The nonce is too short.");
		}

		SubjectKey = SshCertificateKeys.ReadSubject(ref reader, format.PlainType, limits.MinimumRsaKeySize);
		Serial = reader.ReadUInt64();
		uint role = reader.ReadUInt32();
		Role = role is (uint)SshCertificateRole.User or (uint)SshCertificateRole.Host
			? (SshCertificateRole)role
			: throw Malformed("The certificate has neither the user nor the host role.");
		Identifier = reader.ReadText();
		_principals = Field(blob, ref reader);
		CheckPrincipals(_principals.Span, limits);
		ValidAfter = reader.ReadUInt64();
		ValidBefore = reader.ReadUInt64();
		_criticalOptions = Field(blob, ref reader);
		CheckOptions(_criticalOptions.Span, critical: true);
		_extensions = Field(blob, ref reader);
		CheckOptions(_extensions.Span, critical: false);

		// Whatever is reserved is ignored.
		_ = reader.ReadString();
		SignatureKey = ReadSignatureKey(Field(blob, ref reader), limits);
		SignedData = blob[..(blob.Length - reader.Remaining)];
		Signature = Field(blob, ref reader);

		if (reader.Remaining != 0)
		{
			throw Malformed("Data follows the signature.");
		}
	}

	/// <summary>Gets the certificate as a public key.</summary>
	/// <value>Its type is the certificate type and its blob the whole certificate.</value>
	public SshPublicKey PublicKey { get; }

	/// <summary>Gets the certified key.</summary>
	/// <value>The plain public key.</value>
	public SshPublicKey SubjectKey { get; }

	/// <summary>Gets the nonce.</summary>
	/// <value>At least 16 bytes.</value>
	public ReadOnlyMemory<byte> Nonce { get; }

	/// <summary>Gets the serial number.</summary>
	/// <value>The number the authority gave.</value>
	public ulong Serial { get; }

	/// <summary>Gets what the certificate identifies.</summary>
	/// <value>A user or a host.</value>
	public SshCertificateRole Role { get; }

	/// <summary>Gets the identifier for logs.</summary>
	/// <value>Free text of the authority.</value>
	public string Identifier { get; }

	/// <summary>Gets the principals: user names or host names.</summary>
	/// <value>In the order of the certificate.</value>
	public IReadOnlyList<string> Principals => _principalList ??= ReadPrincipals(_principals.Span);

	/// <summary>Gets when the certificate starts to be valid.</summary>
	/// <value>In seconds since 1970; valid from this second on.</value>
	public ulong ValidAfter { get; }

	/// <summary>Gets when the certificate ends.</summary>
	/// <value>In seconds since 1970; not valid from this second on, and all one bits never ends.</value>
	public ulong ValidBefore { get; }

	/// <summary>Gets the critical options.</summary>
	/// <value>Sorted by name.</value>
	public IReadOnlyList<SshCertificateOption> CriticalOptions => _criticalList ??= ReadOptions(_criticalOptions);

	/// <summary>Gets the extensions.</summary>
	/// <value>Sorted by name.</value>
	public IReadOnlyList<SshCertificateOption> Extensions => _extensionList ??= ReadOptions(_extensions);

	/// <summary>Gets the key of the authority.</summary>
	/// <value>A plain public key.</value>
	public SshPublicKey SignatureKey { get; }

	/// <summary>Gets the signature of the authority.</summary>
	/// <value>The signature blob.</value>
	public ReadOnlyMemory<byte> Signature { get; }

	internal SshCertificateFormat Format { get; }

	// From the type to the signature key, which the authority signs.
	internal ReadOnlyMemory<byte> SignedData { get; }

	/// <summary>Reads a certificate.</summary>
	/// <param name="blob">The encoded certificate, which is not copied.</param>
	/// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The certificate.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when the blob is not a well formed certificate or goes beyond a limit.
	/// </exception>
	public static SshCertificate Parse(ReadOnlyMemory<byte> blob, SshCertificateLimits? limits = null)
	{
		try
		{
			return new SshCertificate(blob, limits ?? new SshCertificateLimits());
		}
		catch (SshException exception) when (exception is not SshKeyException)
		{
			throw Malformed("The certificate is damaged.", exception);
		}
	}

	/// <summary>Gets the text a string option holds, whose shape was checked when the certificate was read.</summary>
	internal static string Text(SshCertificateOption option)
	{
		SshDataReader reader = new(option.Data.Span);

		return reader.ReadText();
	}

	private static ReadOnlyMemory<byte> Field(ReadOnlyMemory<byte> blob, ref SshDataReader reader)
	{
		int length = reader.ReadString().Length;

		return blob.Slice(blob.Length - reader.Remaining - length, length);
	}

	private static void CheckPrincipals(ReadOnlySpan<byte> list, SshCertificateLimits limits)
	{
		SshDataReader reader = new(list);
		int count = 0;

		while (reader.Remaining > 0)
		{
			ReadOnlySpan<byte> name = reader.ReadString();

			if (++count > limits.MaximumPrincipals || name.Length > limits.MaximumPrincipalLength)
			{
				throw Malformed("The certificate has more or longer principals than are accepted.");
			}

			if (!Utf8.IsValid(name))
			{
				throw Malformed("A principal is not UTF-8.");
			}
		}
	}

	// Names and values in pairs, in the order of their bytes and each once; flags are empty and text is one string.
	private static void CheckOptions(ReadOnlySpan<byte> options, bool critical)
	{
		SshDataReader reader = new(options);
		ReadOnlySpan<byte> last = default;

		while (reader.Remaining > 0)
		{
			ReadOnlySpan<byte> name = reader.ReadString();
			ReadOnlySpan<byte> value = reader.ReadString();

			// Gap EXP-G5.
			if (name.IsEmpty || !Utf8.IsValid(name) || (!last.IsEmpty && name.SequenceCompareTo(last) <= 0))
			{
				throw Malformed("The options are not sorted by name, or a name comes twice.");
			}

			last = name;
			string text = Encoding.UTF8.GetString(name);

			// Gap EXP-G29.
			if (IsFlag(text, critical) && !value.IsEmpty)
			{
				throw Malformed("An option that is a flag has a value.");
			}

			if (critical && text is FORCE_COMMAND or SOURCE_ADDRESS)
			{
				SshDataReader nested = new(value);

				if (!Utf8.IsValid(nested.ReadString()) || nested.Remaining != 0)
				{
					throw Malformed("The value of an option is not one text.");
				}
			}
		}
	}

	private static bool IsFlag(string name, bool critical) => critical
		? name == VERIFY_REQUIRED
		: name is "no-touch-required" or "permit-X11-forwarding" or "permit-agent-forwarding" or "permit-port-forwarding" or "permit-pty"
			or "permit-user-rc";

	private static List<string> ReadPrincipals(ReadOnlySpan<byte> list)
	{
		SshDataReader reader = new(list);
		List<string> principals = [];

		while (reader.Remaining > 0)
		{
			principals.Add(reader.ReadText());
		}

		return principals;
	}

	private static List<SshCertificateOption> ReadOptions(ReadOnlyMemory<byte> options)
	{
		SshDataReader reader = new(options.Span);
		List<SshCertificateOption> read = [];

		while (reader.Remaining > 0)
		{
			read.Add(new SshCertificateOption(reader.ReadText(), Field(options, ref reader)));
		}

		return read;
	}

	// The authority signs with a plain key: a certificate is not accepted as one.
	private static SshPublicKey ReadSignatureKey(ReadOnlyMemory<byte> blob, SshCertificateLimits limits)
	{
		SshDataReader reader = new(blob.Span);
		string type = reader.ReadName();

		if (SshCertificateFormat.TryGet(type, out _) || type.EndsWith(SshCertificateFormat.STANDARD, StringComparison.Ordinal)
			|| type.EndsWith(SshCertificateFormat.Vendor, StringComparison.Ordinal))
		{
			throw Malformed("The signature key is a certificate.");
		}

		if (type == SshCertificateFormat.RSA)
		{
			SshCertificateKeys.CheckRsaKey(blob.Span, limits.MinimumRsaKeySize);
		}

		return new SshPublicKey { KeyType = type, Blob = blob };
	}

	private static SshKeyException Malformed(string message, Exception? inner = null) => new(message, inner) { Failure = SshKeyFailure.Malformed };
}
