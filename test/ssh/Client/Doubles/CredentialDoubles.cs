// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A key held elsewhere: it signs on request and hands out no private key.</summary>
internal sealed class SignerDouble : ISshSigner
{
	public SignerDouble(string keyType = "ssh-ed25519", params string[] algorithms)
	{
		PublicKey = new SshPublicKey
		{
			KeyType = keyType,
			Blob = new PeerDataWriter().WriteString(keyType).WriteString(RandomNumberGenerator.GetBytes(32)).ToArray(),
		};
		Algorithms = algorithms.Length == 0 ? [keyType] : algorithms;
	}

	public SshPublicKey PublicKey { get; }

	public IReadOnlyList<string> Algorithms { get; }

	/// <summary>Gets what every signing fails with, when it fails.</summary>
	public Exception? Failure { get; init; }

	/// <summary>Gets what runs before a signature is given.</summary>
	public Func<CancellationToken, Task>? BeforeSigning { get; init; }

	/// <summary>Gets what was signed, in order.</summary>
	public List<(string Algorithm, byte[] Data, byte[] Signature)> Signed { get; } = [];

	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (Failure is not null)
		{
			throw Failure;
		}

		if (BeforeSigning is not null)
		{
			await BeforeSigning(cancellationToken);
		}

		byte[] signature = new PeerDataWriter().WriteString(algorithm).WriteString(RandomNumberGenerator.GetBytes(64)).ToArray();
		Signed.Add((algorithm, data.ToArray(), signature));

		return signature.ToArray();
	}
}

/// <summary>Gives a password, and a new one, in arrays it keeps to see whether they were overwritten.</summary>
internal sealed class PasswordProviderDouble(string password, string? newPassword = null) : ISshPasswordProvider
{
	public List<char[]> Given { get; } = [];

	public List<SshPasswordRequest> PasswordRequests { get; } = [];

	public List<SshPasswordRequest> NewPasswordRequests { get; } = [];

	public bool AllOverwritten => Given.All(static value => value.All(static character => character == '\0'));

	public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default)
	{
		PasswordRequests.Add(request);

		return Give(password);
	}

	public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default)
	{
		NewPasswordRequests.Add(request);

		return Give(newPassword);
	}

	private ValueTask<char[]?> Give(string? value)
	{
		char[]? copy = value?.ToCharArray();

		if (copy is not null)
		{
			Given.Add(copy);
		}

		return ValueTask.FromResult(copy);
	}
}

/// <summary>Answers every question with the same text.</summary>
internal sealed class PromptHandlerDouble(string answer = "123456") : ISshPromptHandler
{
	public List<SshPromptRequest> Requests { get; } = [];

	/// <summary>Gets what runs before an answer is given.</summary>
	public Func<CancellationToken, Task>? BeforeAnswer { get; init; }

	public async ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Add(request);

		if (BeforeAnswer is not null)
		{
			await BeforeAnswer(cancellationToken);
		}

		return [.. request.Round.Prompts.Select(_ => answer.ToCharArray())];
	}
}

/// <summary>Keeps every banner.</summary>
internal sealed class BannerHandlerDouble : ISshBannerHandler
{
	public List<SshBanner> Banners { get; } = [];

	public ValueTask HandleAsync(SshBanner banner, CancellationToken cancellationToken = default)
	{
		Banners.Add(banner);

		return ValueTask.CompletedTask;
	}
}
