// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Enumeration;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

// The steps that only read. Names, types and sizes come from the server, so each is checked and every walk is bounded
internal sealed partial class FtpSteps
{
	// NAME_MAX is 255 bytes on the common file systems and PATH_MAX is 4096; both leave room for the unusual ones
	private const int MAX_NAME_LENGTH = 1_024;
	private const int MAX_PATH_LENGTH = 4_096;
	private const int MAX_PATTERN_LENGTH = 1_024;

	/// <inheritdoc/>
	public Task<FtpListResultV1> ListV1Async(FtpListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => List(request), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FtpExistsResultV1> ExistsV1Async(FtpExistsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(request.Connection, context, () => Exists(request), cancellationToken);
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpExistsResultV1>> Exists(FtpExistsRequestV1 request)
	{
		RequirePath(request.RemotePath);
		return async (session, cancellationToken) =>
			await session.FindAsync(request.RemotePath, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false) is { } found
				? new FtpExistsResultV1(Exists: true, found.IsDirectory, found.IsDirectory ? 0 : Math.Max(0, found.Size), Written(found))
				: new FtpExistsResultV1(Exists: false);
	}

	private Func<IFtpConnection, CancellationToken, Task<FtpListResultV1>> List(FtpListRequestV1 request)
	{
		RequirePath(request.RemotePath);
		if (request.MaxEntries <= 0)
		{
			throw Refused("MaxEntries must be greater than zero.");
		}

		if (request.Pattern?.Length > MAX_PATTERN_LENGTH)
		{
			throw Refused($"Pattern is longer than {MAX_PATTERN_LENGTH} characters.");
		}

		return (session, cancellationToken) => ListAsync(session, request, cancellationToken);
	}

	private async Task<FtpListResultV1> ListAsync(IFtpConnection session, FtpListRequestV1 request, CancellationToken cancellationToken)
	{
		string? canonical = await session.EnterAsync(request.RemotePath, cancellationToken).ConfigureAwait(false);
		if (canonical is null)
		{
			throw Refused(await session.FindAsync(request.RemotePath, options.MaxListVisitedEntries, cancellationToken).ConfigureAwait(false) is null
				? $"Remote folder '{request.RemotePath}' does not exist."
				: $"Remote path '{request.RemotePath}' is not a folder.");
		}

		int limit = Math.Min(request.MaxEntries ?? options.MaxListEntries, options.MaxListEntries);
		List<FtpEntryV1> entries = [];
		int visited = 0;
		bool leftOut = false;

		// A queued folder holds its own name only and shares the two names of its parent, so the queue stays small
		Queue<(string Parent, string CanonicalParent, string Name)?> folders = new([null]);
		while (folders.TryDequeue(out (string Parent, string CanonicalParent, string Name)? below))
		{
			string prefix = request.RemotePath.TrimEnd('/');
			if (below is { } queued)
			{
				prefix = $"{queued.Parent}/{queued.Name}";
				string expected = Join(queued.CanonicalParent, queued.Name);
				canonical = await session.EnterAsync(expected, cancellationToken).ConfigureAwait(false);

				// Gone since it was listed, or now a link that leads elsewhere, which is not followed
				if (!string.Equals(canonical, expected, StringComparison.Ordinal))
				{
					leftOut |= canonical is not null;
					continue;
				}
			}

			await foreach (FtpRemoteEntry entry in session.ListAsync(cancellationToken).ConfigureAwait(false))
			{
				if (++visited > options.MaxListVisitedEntries)
				{
					return new FtpListResultV1(entries, Truncated: true);
				}

				RequireName(entry.Name);
				if (entry.Name is "." or "..")
				{
					continue;
				}

				if (prefix.Length + 1 + entry.Name.Length > MAX_PATH_LENGTH)
				{
					throw Refused($"The server returned a path longer than {MAX_PATH_LENGTH} characters.");
				}

				if (request.Recursive && entry is { IsDirectory: true, IsLink: false })
				{
					folders.Enqueue((prefix, canonical!, entry.Name));
				}

				if (request.Pattern is not null && !FileSystemName.MatchesSimpleExpression(request.Pattern, entry.Name, ignoreCase: false))
				{
					continue;
				}

				if (entries.Count == limit)
				{
					return new FtpListResultV1(entries, Truncated: true);
				}

				entries.Add(Describe(entry, $"{prefix}/{entry.Name}"));
			}
		}

		return new FtpListResultV1(entries, leftOut);
	}

	private static void RequireName(string name)
	{
		// The name itself stays out of the message: it is as long as the server likes
		string? fault = name.Length switch
		{
			0 => "an entry with no name",
			> MAX_NAME_LENGTH => $"a name longer than {MAX_NAME_LENGTH} characters",
			_ when name.Contains('/', StringComparison.Ordinal) => "a name that holds a slash",
			_ when name.Any(char.IsControl) => "a name that holds a control character",
			_ => null,
		};
		if (fault is not null)
		{
			throw Refused($"The server returned {fault}.");
		}
	}

	private static FtpEntryV1 Describe(FtpRemoteEntry entry, string fullPath)
	{
		bool isFolder = entry is { IsDirectory: true, IsLink: false };
		return new FtpEntryV1(
			entry.Name,
			fullPath,
			isFolder,
			entry.IsLink,
			isFolder || entry.IsLink ? 0 : Math.Max(0, entry.Size),
			Written(entry));
	}

	private static DateTimeOffset? Written(FtpRemoteEntry entry)
		=> entry.ModifiedUtc is { } written ? new DateTimeOffset(DateTime.SpecifyKind(written, DateTimeKind.Utc)) : null;

	// A folder name that ends in a slash is the root
	private static string Join(string folder, string name) => $"{folder.TrimEnd('/')}/{name}";
}
