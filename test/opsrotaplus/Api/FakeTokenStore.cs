// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// One token and its alert, answering as the PostgreSQL store does.
/// </summary>
internal sealed class FakeTokenStore : IOpsRotaPlusAcknowledgeTokenStore
{
	/// <summary>The token of the link: 32 bytes as base64url text, of which the store holds the SHA-256.</summary>
	public string Token { get; } = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

	public bool Used { get; set; }

	public bool Expired { get; set; }

	public AlertStatus Status { get; set; } = AlertStatus.Open;

	public DateTime? AcknowledgedAt { get; set; }

	public List<string> Calls { get; } = [];

	public Exception? FindFailure { get; set; }

	public Exception? ConsumeFailure { get; set; }

	/// <summary>Gets or sets what a find waits for, with the token of its caller.</summary>
	public Func<CancellationToken, Task>? FindWait { get; set; }

	public Task CreateAsync(AcknowledgeTokenCreateRequest request, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	public async Task<AcknowledgeToken?> FindAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default)
	{
		Calls.Add("find");

		if (FindWait is { } wait)
		{
			await wait(cancellationToken).ConfigureAwait(false);
		}

		if (FindFailure is not null)
		{
			throw FindFailure;
		}

		return Matches(tokenHash)
			? new AcknowledgeToken
			{
				AlertId = Samples.Id,
				UserId = Samples.OtherId,
				State = Expired ? AcknowledgeTokenState.Expired : Used ? AcknowledgeTokenState.Used : AcknowledgeTokenState.Unused,
				AlertStatus = Status,
				AlertAcknowledgedAt = AcknowledgedAt
			}
			: null;
	}

	public Task<AcknowledgeTokenUse?> ConsumeAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default)
	{
		Calls.Add("consume");

		if (ConsumeFailure is not null)
		{
			return Task.FromException<AcknowledgeTokenUse?>(ConsumeFailure);
		}

		if (!Matches(tokenHash) || Used || Expired || Status == AlertStatus.Resolved)
		{
			return Task.FromResult<AcknowledgeTokenUse?>(null);
		}

		Used = true;
		return Task.FromResult<AcknowledgeTokenUse?>(new AcknowledgeTokenUse { AlertId = Samples.Id, UserId = Samples.OtherId });
	}

	private bool Matches(ReadOnlyMemory<byte> hash) => hash.Span.SequenceEqual(SHA256.HashData(Encoding.UTF8.GetBytes(Token)));
}
