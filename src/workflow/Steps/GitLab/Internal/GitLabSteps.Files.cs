// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>The file steps.</summary>
internal sealed partial class GitLabSteps
{
	private const string GET_FILE_STEP = "GitLab/GetFile";

	private const string COMMIT_FILE_STEP = "GitLab/CommitFile";

	private const string BASE64 = "base64";

	// Refuses what is not UTF-8 instead of replacing it, which would give or write other bytes
	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <inheritdoc />
	public Task<GitLabGetFileResultV1> GetFileV1Async(
		GitLabGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(GET_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_get_file", () => ReadFileAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabCommitFileResultV1> CommitFileV1Async(
		GitLabCommitFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(COMMIT_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_commit_file", () => CommitAsync(request, call, cancellationToken), cancellationToken);
	}

	private static StepFailureException FileRefused(GitLabCall call, string what)
		=> new($"{call.Step} through the connection '{call.Connection}' {what}.", (FailureDetails?)null);

	private static StepFailureException TooLarge(GitLabCall call)
		=> FileRefused(call, string.Create(CultureInfo.InvariantCulture, $"got a file that is larger than {GitLabLimits.MAX_FILE_BYTES} bytes"));

	private static string TextOf(GitLabFileReply file, GitLabCall call)
	{
		if (file.Size > GitLabLimits.MAX_FILE_BYTES)
		{
			throw TooLarge(call);
		}

		if (file.Encoding != BASE64 || file.Content is null)
		{
			throw GitLabClient.NoResult(call);
		}

		byte[] content;
		try
		{
			content = Convert.FromBase64String(file.Content);
		}
		catch (FormatException)
		{
			throw GitLabClient.NoResult(call);
		}

		if (content.Length > GitLabLimits.MAX_FILE_BYTES)
		{
			throw TooLarge(call);
		}

		try
		{
			return _utf8.GetString(content);
		}
		catch (DecoderFallbackException)
		{
			throw FileRefused(call, "got a file that is not UTF-8 text");
		}
	}

	private static byte[] BytesOf(string content)
	{
		// A character takes one byte or more, so a text this long is not encoded at all
		if (content.Length <= GitLabLimits.MAX_FILE_BYTES)
		{
			byte[] bytes = _utf8.GetBytes(content);
			if (bytes.Length <= GitLabLimits.MAX_FILE_BYTES)
			{
				return bytes;
			}
		}

		throw new ArgumentException(
			string.Create(CultureInfo.InvariantCulture, $"The content of a file is at most {GitLabLimits.MAX_FILE_BYTES} bytes as UTF-8."),
			nameof(content));
	}

	private async Task<GitLabGetFileResultV1> ReadFileAsync(
		GitLabGetFileRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		GitLabPaths.CheckFile(request.Path);

		// GitLab asks for a ref; HEAD is the default branch
		string reference = request.Ref is { Length: > 0 } named ? named : "HEAD";
		string path = $"{GitLabPaths.Project(request.Project)}/repository/files/{Uri.EscapeDataString(request.Path)}"
			+ $"?ref={Uri.EscapeDataString(reference)}";

		GitLabReply<GitLabFileReply> file = await Client.GetAsync(
			call, path, GitLabJsonContext.Default.GitLabFileReply, cancellationToken).ConfigureAwait(false);
		string text = TextOf(file.Body, call);
		return file.Text(file.Body.FilePath, GitLabLimits.MAX_URL_LENGTH) is { } name && file.Text(file.Body.LastCommitId) is { } commit
			? new GitLabGetFileResultV1(name, commit, file.Redaction.Redact(text))
			: throw GitLabClient.NoResult(call);
	}

	private async Task<GitLabCommitFileResultV1> CommitAsync(
		GitLabCommitFileRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request.Content);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Message);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Branch);
		GitLabPaths.CheckFile(request.Path);
		string commits = GitLabPaths.Project(request.Project) + "/repository/commits";

		// The commits API gives the id of the commit, which the API of a single file does not
		string? last = request.LastCommitId is { Length: > 0 } named ? named : null;
		GitLabCommitAction change = new(
			last is null ? "create" : "update", request.Path, Convert.ToBase64String(BytesOf(request.Content)), BASE64, last);

		GitLabReply<GitLabCommitReply?> committed = await Client.SendAsync(
			call, HttpMethod.Post, commits, new GitLabNewCommit(request.Branch, request.Message, [change]),
			GitLabJsonContext.Default.GitLabNewCommit, GitLabJsonContext.Default.GitLabCommitReply, cancellationToken).ConfigureAwait(false);
		return committed.Text(committed.Body?.Id) is { } id
			? new GitLabCommitFileResultV1(request.Path, id)
			: throw GitLabClient.NoResult(call);
	}
}
