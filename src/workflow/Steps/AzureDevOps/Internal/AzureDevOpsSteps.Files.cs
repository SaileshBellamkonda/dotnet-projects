// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The file steps.</summary>
internal sealed partial class AzureDevOpsSteps
{
	private const string GET_FILE_STEP = "AzureDevOps/GetFile";

	private const string PUSH_FILE_STEP = "AzureDevOps/PushFile";

	private const string BASE64 = "base64encoded";

	// Refuses what is not text instead of replacing it, which would write other bytes
	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <inheritdoc />
	public Task<AzureDevOpsGetFileResultV1> GetFileV1Async(
		AzureDevOpsGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(GET_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_get_file", () => ReadFileAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsPushFileResultV1> PushFileV1Async(
		AzureDevOpsPushFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(PUSH_FILE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_push_file", () => PushAsync(request, call, cancellationToken), cancellationToken);
	}

	// The path as Azure DevOps names it, from the root with '/'
	private static string FromRoot(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		string below = path.StartsWith('/') ? path[1..] : path;
		return below.Split('/').Any(static part => part is "" or "." or "..")
			? throw new ArgumentException("The path of a file does not end with '/' and has no part that is empty, '.' or '..'.", nameof(path))
			: "/" + below;
	}

	private static string ItemQuery(string repository, string file) => $"{repository}/items?path={Uri.EscapeDataString(file)}";

	private static StepFailureException FileRefused(AzureDevOpsCall call, string what)
		=> new($"{call.Step} through the connection '{call.Connection}' {what}.", (FailureDetails?)null);

	private static byte[] BytesOf(string content)
	{
		// A character takes one byte or more, so a text this long is not encoded at all
		if (content.Length <= AzureDevOpsLimits.MAX_FILE_BYTES)
		{
			byte[] bytes = _utf8.GetBytes(content);
			if (bytes.Length <= AzureDevOpsLimits.MAX_FILE_BYTES)
			{
				return bytes;
			}
		}

		throw new ArgumentException(
			string.Create(CultureInfo.InvariantCulture, $"The content of a file is at most {AzureDevOpsLimits.MAX_FILE_BYTES} bytes as UTF-8."),
			nameof(content));
	}

	private static string TextOf(AzureDevOpsItemReply item, AzureDevOpsCall call)
	{
		if (item.IsFolder)
		{
			throw FileRefused(call, "got a folder, not a file");
		}

		if (item.ContentMetadata?.IsBinary == true)
		{
			throw FileRefused(call, "got a file that is not text");
		}

		string content = item.Content ?? throw AzureDevOpsClient.NoResult(call);
		return content.Length > AzureDevOpsLimits.MAX_FILE_BYTES || Encoding.UTF8.GetByteCount(content) > AzureDevOpsLimits.MAX_FILE_BYTES
			? throw FileRefused(
				call, string.Create(CultureInfo.InvariantCulture, $"got a file that is larger than {AzureDevOpsLimits.MAX_FILE_BYTES} bytes"))
			: content;
	}

	private async Task<AzureDevOpsGetFileResultV1> ReadFileAsync(
		AzureDevOpsGetFileRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string path = ItemQuery(Repository(request.Project, request.Repository), FromRoot(request.Path))
			+ "&includeContent=true&includeContentMetadata=true";
		if (request.Branch is { Length: > 0 } branch)
		{
			path += $"&versionDescriptor.version={Uri.EscapeDataString(AzureDevOpsRefs.Short(branch)!)}&versionDescriptor.versionType=branch";
		}

		AzureDevOpsReply<AzureDevOpsItemReply> item = await Client.GetAsync(
			call, path, AzureDevOpsJsonContext.Default.AzureDevOpsItemReply, cancellationToken).ConfigureAwait(false);
		string text = TextOf(item.Body, call);

		return item.Text(item.Body.Path, AzureDevOpsLimits.MAX_URL_LENGTH) is { } name && item.Text(item.Body.CommitId) is { } commit
			? new AzureDevOpsGetFileResultV1(name, commit, item.Redaction.Redact(text))
			: throw AzureDevOpsClient.NoResult(call);
	}

	private async Task<AzureDevOpsPushFileResultV1> PushAsync(
		AzureDevOpsPushFileRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string file = FromRoot(request.Path);
		ArgumentNullException.ThrowIfNull(request.Content);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Message);
		string branch = AzureDevOpsRefs.Full(request.Branch);
		string content = Convert.ToBase64String(BytesOf(request.Content));
		string repository = Repository(request.Project, request.Repository);

		string old = request.OldObjectId is { Length: > 0 } expected
			? expected
			: await TipAsync(repository, branch, call, cancellationToken).ConfigureAwait(false);

		// A push says whether it adds or edits, which is what the branch holds at the commit that the push is for
		AzureDevOpsReply<AzureDevOpsItemReply>? current = await Client.FindAsync(
			call,
			$"{ItemQuery(repository, file)}&versionDescriptor.version={Uri.EscapeDataString(old)}&versionDescriptor.versionType=commit",
			AzureDevOpsJsonContext.Default.AzureDevOpsItemReply, cancellationToken).ConfigureAwait(false);
		if (current?.Body.IsFolder == true)
		{
			throw FileRefused(call, "found a folder at the path of the file");
		}

		AzureDevOpsChange change = new(
			current is null ? "add" : "edit", new AzureDevOpsItemName(file), new AzureDevOpsNewContent(content, BASE64));
		AzureDevOpsNewPush push = new([new AzureDevOpsRefUpdate(branch, old)], [new AzureDevOpsNewCommit(request.Message, [change])]);

		// The message is what Azure DevOps acts on, and goes as it is written
		AzureDevOpsReply<AzureDevOpsPushReply?> pushed = await Client.SendAsync(
			call, HttpMethod.Post, repository + "/pushes", push, AzureDevOpsJsonContext.Default.AzureDevOpsNewPush,
			AzureDevOpsJsonContext.Default.AzureDevOpsPushReply, cancellationToken).ConfigureAwait(false);
		return pushed.Text(pushed.Body?.Commits is [.., { } commit] ? commit.CommitId : null) is { } id
			? new AzureDevOpsPushFileResultV1(file, id)
			: throw AzureDevOpsClient.NoResult(call);
	}

	// The commit that a branch is at. The list holds every branch that starts with the name.
	private async Task<string> TipAsync(string repository, string branch, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		bool Named(AzureDevOpsRefReply found) => string.Equals(found.Name, branch, StringComparison.Ordinal);

		AzureDevOpsReply<IReadOnlyList<AzureDevOpsRefReply>> refs = await Client.ListAsync(
			call, $"{repository}/refs?filter={Uri.EscapeDataString(branch["refs/".Length..])}",
			AzureDevOpsJsonContext.Default.AzureDevOpsListAzureDevOpsRefReply, AzureDevOpsLimits.MAX_ITEMS, Named, cancellationToken)
			.ConfigureAwait(false);
		return refs.Body.FirstOrDefault(Named)?.ObjectId is { Length: > 0 } commit
			? commit
			: throw FileRefused(call, "found no branch of that name");
	}
}
