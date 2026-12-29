// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The file steps.</summary>
internal sealed partial class GitHubSteps
{
	private const string GET_FILE_STEP = "GitHub/GetFile";

	private const string PUT_FILE_STEP = "GitHub/PutFile";

	// Refuses what is not UTF-8 instead of replacing it, which would give or write other bytes
	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <inheritdoc />
	public Task<GitHubGetFileResultV1> GetFileV1Async(
		GitHubGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(GET_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_get_file", () => ReadFileAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubPutFileResultV1> PutFileV1Async(
		GitHubPutFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(PUT_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_put_file", () => WriteFileAsync(request, call, cancellationToken), cancellationToken);
	}

	private static StepFailureException FileRefused(GitHubCall call, string what)
		=> new($"{call.Step} through the connection '{call.Connection}' {what}.", (FailureDetails?)null);

	private static StepFailureException TooLarge(GitHubCall call)
		=> FileRefused(call, string.Create(CultureInfo.InvariantCulture, $"got a file that is larger than {GitHubLimits.MAX_FILE_BYTES} bytes"));

	private static GitHubContentReply Entry(JsonNode answer, GitHubCall call)
	{
		// GitHub gives a directory as the list of what it holds
		if (answer is JsonArray)
		{
			throw FileRefused(call, "got a path that names a directory");
		}

		try
		{
			return answer.Deserialize(GitHubJsonContext.Default.GitHubContentReply) ?? throw GitHubClient.NoResult(call);
		}
		catch (JsonException)
		{
			throw GitHubClient.NoResult(call);
		}
	}

	// The content of the answer, which GitHub writes as base64 in lines
	private static string TextOf(GitHubContentReply file, GitHubCall call)
	{
		if (file.Type != "file")
		{
			throw file.Type is null ? GitHubClient.NoResult(call) : FileRefused(call, "got a path that is not a file");
		}

		if (file.Size > GitHubLimits.MAX_FILE_BYTES || file.Encoding == "none")
		{
			throw TooLarge(call);
		}

		if (file.Encoding != "base64" || file.Content is null)
		{
			throw GitHubClient.NoResult(call);
		}

		byte[] content;
		try
		{
			content = Convert.FromBase64String(file.Content);
		}
		catch (FormatException)
		{
			throw GitHubClient.NoResult(call);
		}

		if (content.Length > GitHubLimits.MAX_FILE_BYTES)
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
		if (content.Length <= GitHubLimits.MAX_FILE_BYTES)
		{
			byte[] bytes = _utf8.GetBytes(content);
			if (bytes.Length <= GitHubLimits.MAX_FILE_BYTES)
			{
				return bytes;
			}
		}

		throw new ArgumentException(
			string.Create(CultureInfo.InvariantCulture, $"The content of a file is at most {GitHubLimits.MAX_FILE_BYTES} bytes as UTF-8."),
			nameof(content));
	}

	private async Task<GitHubGetFileResultV1> ReadFileAsync(
		GitHubGetFileRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		string path = GitHubPaths.Content(request.Owner, request.Repository, request.Path);
		if (request.Ref is { Length: > 0 } reference)
		{
			path += "?ref=" + Uri.EscapeDataString(reference);
		}

		GitHubReply<JsonNode> answer = await Client.GetAsync(
			call, path, GitHubJsonContext.Default.JsonNode, cancellationToken).ConfigureAwait(false);
		GitHubContentReply file = Entry(answer.Body, call);
		string text = TextOf(file, call);
		return answer.Text(file.Path, GitHubLimits.MAX_URL_LENGTH) is { } name && answer.Text(file.Sha) is { } sha
			? new GitHubGetFileResultV1(name, sha, answer.Redaction.Redact(text))
			: throw GitHubClient.NoResult(call);
	}

	private async Task<GitHubPutFileResultV1> WriteFileAsync(
		GitHubPutFileRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request.Content);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Message);
		string path = GitHubPaths.Content(request.Owner, request.Repository, request.Path);

		GitHubNewContent content = new(request.Message, Convert.ToBase64String(BytesOf(request.Content)), request.Branch, request.Sha);
		GitHubReply<GitHubWrittenReply?> written = await Client.SendAsync(
			call, HttpMethod.Put, path, content,
			GitHubJsonContext.Default.GitHubNewContent, GitHubJsonContext.Default.GitHubWrittenReply, cancellationToken).ConfigureAwait(false);
		return written.Body is { } reply
			&& written.Text(reply.Content?.Path, GitHubLimits.MAX_URL_LENGTH) is { } name
			&& written.Text(reply.Content?.Sha) is { } sha
			&& written.Text(reply.Commit?.Sha) is { } commit
				? new GitHubPutFileResultV1(name, sha, commit)
				: throw GitHubClient.NoResult(call);
	}
}
