// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Enumeration;

namespace GoldBull.Workflow.Steps.Ssh.Internal;

// The steps that only read. Names, types and sizes come from the server, so each is checked and every walk is bounded.
internal sealed partial class SftpSteps
{
	// NAME_MAX is 255 bytes on the common file systems and PATH_MAX is 4096; both leave room for the unusual ones
	private const int MAX_NAME_LENGTH = 1_024;
	private const int MAX_PATH_LENGTH = 4_096;
	private const int MAX_PATTERN_LENGTH = 1_024;

	private readonly Func<SshConnectionContext, CancellationToken, Task<ISftpBrowser>>? _openBrowser;

	/// <summary>Initializes a new instance whose reading steps use a given connection to the server.</summary>
	/// <param name="sshOptions">The SSH options.</param>
	/// <param name="logger">The optional logger.</param>
	/// <param name="meterFactory">The optional meter factory.</param>
	/// <param name="openBrowser">Opens the connection, once it is resolved.</param>
	internal SftpSteps(
		SshOptions sshOptions,
		ILogger<SftpSteps>? logger,
		IMeterFactory? meterFactory,
		Func<SshConnectionContext, CancellationToken, Task<ISftpBrowser>> openBrowser)
		: this(sshOptions, logger, meterFactory)
		=> _openBrowser = openBrowser;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpListResultV1> ListV1Async(SftpListRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		RequireRemotePath(request.RemotePath);
		if (request.MaxEntries <= 0)
		{
			throw new StepFailureException("MaxEntries must be greater than zero.", failureDetails: null);
		}

		if (request.Pattern?.Length > MAX_PATTERN_LENGTH)
		{
			throw new StepFailureException($"Pattern is longer than {MAX_PATTERN_LENGTH} characters.", failureDetails: null);
		}

		return ExecuteAsync(
			request.Connection,
			context => BrowseAsync(context, server => ListAsync(server, request, cancellationToken), cancellationToken),
			_listCountV1, _listFailureCountV1, _activeListV1, _listDurationV1, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <c>request.RemotePath</c> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="OperationCanceledException">Thrown, unwrapped, when <paramref name="cancellationToken"/> is canceled.</exception>
	public Task<SftpExistsResultV1> ExistsV1Async(SftpExistsRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		RequireRemotePath(request.RemotePath);

		return ExecuteAsync(
			request.Connection,
			context => BrowseAsync(context, server => ExistsAsync(server, request.RemotePath, cancellationToken), cancellationToken),
			_existsCountV1, _existsFailureCountV1, _activeExistsV1, _existsDurationV1, cancellationToken);
	}

	private static void RequireRemotePath(string remotePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(remotePath);
		if (remotePath.Length > MAX_PATH_LENGTH)
		{
			throw new StepFailureException($"RemotePath is longer than {MAX_PATH_LENGTH} characters.", failureDetails: null);
		}
	}

	private async Task<TResult> BrowseAsync<TResult>(
		SshConnectionContext context, Func<ISftpBrowser, Task<TResult>> operation, CancellationToken cancellationToken)
	{
		using ISftpBrowser server = await (_openBrowser ?? OpenBrowserAsync)(context, cancellationToken).ConfigureAwait(false);
		return await operation(server).ConfigureAwait(false);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned browser owns the client and disposes it.")]
	private async Task<ISftpBrowser> OpenBrowserAsync(SshConnectionContext context, CancellationToken cancellationToken)
	{
		SftpClient client = CreateClient(context);
		try
		{
			await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			client.Dispose();
			throw;
		}

		return new SftpClientBrowser(client);
	}

	private static async Task<SftpExistsResultV1> ExistsAsync(ISftpBrowser server, string path, CancellationToken cancellationToken)
		=> await server.FindAsync(path, cancellationToken).ConfigureAwait(false) is { } found
			? new SftpExistsResultV1(Exists: true, found.IsDirectory, found.IsDirectory ? 0 : Math.Max(0, found.Size), Written(found))
			: new SftpExistsResultV1(Exists: false);

	private async Task<SftpListResultV1> ListAsync(ISftpBrowser server, SftpListRequestV1 request, CancellationToken cancellationToken)
	{
		SftpRemoteEntry root = await server.FindAsync(request.RemotePath, cancellationToken).ConfigureAwait(false)
			?? throw new StepFailureException($"Remote folder '{request.RemotePath}' does not exist.", failureDetails: null);
		if (!root.IsDirectory)
		{
			throw new StepFailureException($"Remote path '{request.RemotePath}' is not a folder.", failureDetails: null);
		}

		int limit = Math.Min(request.MaxEntries ?? _sshOptions.MaxListEntries, _sshOptions.MaxListEntries);
		List<SftpEntryV1> entries = [];
		int visited = 0;
		bool leftOut = false;

		// A queued folder holds its own name only and shares the two names of its parent, so the queue stays small
		Queue<(string Parent, string CanonicalParent, string Name)?> folders = new([null]);
		while (folders.TryDequeue(out (string Parent, string CanonicalParent, string Name)? below))
		{
			string path = below is { } named ? $"{named.Parent}/{named.Name}" : request.RemotePath;
			string prefix = below is null ? path.TrimEnd('/') : path;
			string? expected = below is { } queued ? $"{queued.CanonicalParent}/{queued.Name}" : null;
			try
			{
				await foreach (SftpRemoteEntry entry in server.ListAsync(path, cancellationToken).ConfigureAwait(false))
				{
					if (++visited > _sshOptions.MaxListVisitedEntries)
					{
						return new SftpListResultV1(entries, Truncated: true);
					}

					RequireName(entry.Name);
					string canonical = entry.FullName[..Math.Max(0, entry.FullName.Length - entry.Name.Length - 1)];

					// The server resolves links before it lists: entries from elsewhere mean the folder became a link, which is not followed
					if (expected is not null && !string.Equals(canonical, expected, StringComparison.Ordinal))
					{
						leftOut = true;
						break;
					}

					if (entry.Name is "." or "..")
					{
						continue;
					}

					if (prefix.Length + 1 + entry.Name.Length > MAX_PATH_LENGTH)
					{
						throw new StepFailureException($"The server returned a path longer than {MAX_PATH_LENGTH} characters.", failureDetails: null);
					}

					if (request.Recursive && entry is { IsDirectory: true, IsLink: false })
					{
						folders.Enqueue((prefix, canonical, entry.Name));
					}

					if (request.Pattern is not null && !FileSystemName.MatchesSimpleExpression(request.Pattern, entry.Name, ignoreCase: false))
					{
						continue;
					}

					if (entries.Count == limit)
					{
						return new SftpListResultV1(entries, Truncated: true);
					}

					entries.Add(Describe(entry, $"{prefix}/{entry.Name}"));
				}
			}
			catch (SftpPathNotFoundException) when (below is not null)
			{
				// Removed since its parent was listed
			}
		}

		return new SftpListResultV1(entries, leftOut);
	}

	private static void RequireName(string name)
	{
		// The name itself stays out of the message: it is as long as the server likes
		string? fault = name.Length switch
		{
			0 => "an entry with no name",
			> MAX_NAME_LENGTH => $"a name longer than {MAX_NAME_LENGTH} characters",
			_ when name.Contains('/', StringComparison.Ordinal) => "a name that holds a slash",
			_ when name.Contains('\0', StringComparison.Ordinal) => "a name that holds a null character",
			_ => null,
		};
		if (fault is not null)
		{
			throw new StepFailureException($"The server returned {fault}.", failureDetails: null);
		}
	}

	private static SftpEntryV1 Describe(SftpRemoteEntry entry, string fullPath)
	{
		bool isFolder = entry is { IsDirectory: true, IsLink: false };
		return new SftpEntryV1(
			entry.Name,
			fullPath,
			isFolder,
			entry.IsLink,
			isFolder || entry.IsLink ? 0 : Math.Max(0, entry.Size),
			Written(entry));
	}

	private static DateTimeOffset Written(SftpRemoteEntry entry)
		=> new(DateTime.SpecifyKind(entry.LastWriteTimeUtc, DateTimeKind.Utc));
}
