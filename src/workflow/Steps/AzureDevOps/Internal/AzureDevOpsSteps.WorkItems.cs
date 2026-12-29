// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The work item steps.</summary>
internal sealed partial class AzureDevOpsSteps
{
	private const string CREATE_WORK_ITEM_STEP = "AzureDevOps/CreateWorkItem";

	private const string GET_WORK_ITEM_STEP = "AzureDevOps/GetWorkItem";

	private const string UPDATE_WORK_ITEM_STEP = "AzureDevOps/UpdateWorkItem";

	private const string TITLE_PATH = "/fields/System.Title";

	private const string STATE_PATH = "/fields/System.State";

	private const string DESCRIPTION_PATH = "/fields/System.Description";

	private const string TAGS_PATH = "/fields/System.Tags";

	/// <inheritdoc />
	public Task<AzureDevOpsCreateWorkItemResultV1> CreateWorkItemV1Async(
		AzureDevOpsCreateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(CREATE_WORK_ITEM_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_create_work_item", () => CreateAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsGetWorkItemResultV1> GetWorkItemV1Async(
		AzureDevOpsGetWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(GET_WORK_ITEM_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_get_work_item", () => ReadAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsUpdateWorkItemResultV1> UpdateWorkItemV1Async(
		AzureDevOpsUpdateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(UPDATE_WORK_ITEM_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_update_work_item", () => UpdateAsync(request, call, cancellationToken), cancellationToken);
	}

	// The part of a path that the work tracking requests of a project share
	private static string WorkTracking(string project) => AzureDevOpsPaths.Segment(project) + "/_apis/wit";

	// A work item with its links, which hold its address in the browser
	private static string WorkItemPath(string project, long id)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
		return string.Create(CultureInfo.InvariantCulture, $"{WorkTracking(project)}/workitems/{id}?$expand=links");
	}

	private static AzureDevOpsPatchOperation Operation(string op, string path, string value)
		=> new(op, path, JsonSerializer.SerializeToElement(value, AzureDevOpsJsonContext.Default.String));

	// The tags of workflow input. Azure DevOps takes them as one text, so a separator would make two of one.
	private static List<string> Tags(IReadOnlyList<string> tags)
	{
		List<string> kept = [];
		foreach (string tag in tags)
		{
			if (string.IsNullOrWhiteSpace(tag) || tag.AsSpan().ContainsAny(';', ','))
			{
				throw new ArgumentException("A tag has a name without ';' and ','.", nameof(tags));
			}

			string name = tag.Trim();
			if (!AzureDevOpsMarker.IsMarker(name))
			{
				kept.Add(name);
			}
		}

		return kept;
	}

	private static string[] Split(string? tags)
		=> tags?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

	// The id, address and state that every result of a work item holds
	private static (long Id, string Url, string State) Named(AzureDevOpsReply<AzureDevOpsWorkItemReply> item, AzureDevOpsCall call)
		=> item.Body is { Id: > 0, Fields: { } fields, Links.Html.Href: { } address }
			&& item.Text(address, AzureDevOpsLimits.MAX_URL_LENGTH) is { } url
			&& item.Text(fields.State) is { } state
				? (item.Body.Id, url, state)
				: throw AzureDevOpsClient.NoResult(call);

	private static AzureDevOpsCreateWorkItemResultV1 Created(
		AzureDevOpsReply<AzureDevOpsWorkItemReply> item, AzureDevOpsCall call, bool alreadyExisted)
	{
		(long id, string url, string state) = Named(item, call);
		return new AzureDevOpsCreateWorkItemResultV1(id, url, state, alreadyExisted);
	}

	// The item of a reply to a write, which must hold one
	private static AzureDevOpsReply<AzureDevOpsWorkItemReply> Written(AzureDevOpsReply<AzureDevOpsWorkItemReply?> reply, AzureDevOpsCall call)
		=> new(reply.Body ?? throw AzureDevOpsClient.NoResult(call), reply.Redaction);

	private async Task<AzureDevOpsCreateWorkItemResultV1> CreateAsync(
		AzureDevOpsCreateWorkItemRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Title);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Type);
		string path = $"{WorkTracking(request.Project)}/workitems/${AzureDevOpsPaths.Segment(request.Type)}?$expand=links";
		List<string> tags = request.Tags is null ? [] : Tags(request.Tags);

		if (request.IdempotencyKey is { } key)
		{
			string marker = IdempotencyMarker.For(key);
			if (await FindAsync(request.Project, marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return Created(found, call, alreadyExisted: true);
			}

			tags.Add(marker);
		}

		List<AzureDevOpsPatchOperation> document = [Operation("add", TITLE_PATH, request.Title)];
		if (!string.IsNullOrEmpty(request.Description))
		{
			// The field holds HTML
			document.Add(Operation("add", DESCRIPTION_PATH, AzureDevOpsHtml.Encode(request.Description)));
		}

		if (tags.Count > 0)
		{
			document.Add(Operation("add", TAGS_PATH, string.Join("; ", tags)));
		}

		AzureDevOpsReply<AzureDevOpsWorkItemReply?> reply = await Client.SendDocumentAsync(
			call, HttpMethod.Post, path, document, AzureDevOpsJsonContext.Default.AzureDevOpsWorkItemReply, cancellationToken).ConfigureAwait(false);
		return Created(Written(reply, call), call, alreadyExisted: false);
	}

	// The work item that the identity of the connection made with a marker, or null
	private async Task<AzureDevOpsReply<AzureDevOpsWorkItemReply>?> FindAsync(
		string project, string marker, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		Guid me = await AzureDevOpsIdentities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);

		// @project is the project of the address, which takes a name or an id where the field takes a name only
		AzureDevOpsWiqlQuery query = new(
			"SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project AND [System.CreatedBy] = @Me "
			+ $"AND [System.Tags] CONTAINS {Quoted(marker)} ORDER BY [System.CreatedDate] ASC");
		AzureDevOpsReply<AzureDevOpsWiqlReply?> answer = await Client.SendAsync(
			call, HttpMethod.Post,
			string.Create(CultureInfo.InvariantCulture, $"{WorkTracking(project)}/wiql?$top={AzureDevOpsLimits.MAX_SEARCHED_ITEMS}"),
			query, AzureDevOpsJsonContext.Default.AzureDevOpsWiqlQuery, AzureDevOpsJsonContext.Default.AzureDevOpsWiqlReply,
			cancellationToken).ConfigureAwait(false);
		long[] ids = [.. (answer.Body?.WorkItems ?? throw AzureDevOpsClient.NoResult(call))
			.Select(static item => item.Id)
			.Where(static id => id > 0)
			.Take(AzureDevOpsLimits.MAX_SEARCHED_ITEMS)];
		if (ids.Length == 0)
		{
			return null;
		}

		AzureDevOpsReply<AzureDevOpsList<AzureDevOpsWorkItemReply>> items = await Client.GetAsync(
			call, $"{WorkTracking(project)}/workitems?ids={string.Join(',', ids)}&$expand=links",
			AzureDevOpsJsonContext.Default.AzureDevOpsListAzureDevOpsWorkItemReply, cancellationToken).ConfigureAwait(false);
		AzureDevOpsWorkItemReply? found = (items.Body.Value ?? throw AzureDevOpsClient.NoResult(call)).FirstOrDefault(
			item => Guid.TryParse(item.Fields?.CreatedBy?.Id, out Guid creator)
				&& creator == me
				&& Split(item.Fields.Tags).Contains(marker, StringComparer.OrdinalIgnoreCase));
		return found is null ? null : new AzureDevOpsReply<AzureDevOpsWorkItemReply>(found, items.Redaction);
	}

	// A text value of a WIQL query
	private static string Quoted(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

	private async Task<AzureDevOpsGetWorkItemResultV1> ReadAsync(
		AzureDevOpsGetWorkItemRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		AzureDevOpsReply<AzureDevOpsWorkItemReply> item = await Client.GetAsync(
			call, WorkItemPath(request.Project, request.WorkItemId), AzureDevOpsJsonContext.Default.AzureDevOpsWorkItemReply, cancellationToken)
			.ConfigureAwait(false);
		(long id, string url, string state) = Named(item, call);
		AzureDevOpsWorkItemFields fields = item.Body.Fields!;

		// Redacted as one text, so that a secret that holds ';' is still found
		string? tags = item.Text(fields.Tags, AzureDevOpsLimits.MAX_DESCRIPTION_LENGTH);

		return new AzureDevOpsGetWorkItemResultV1(
			id,
			url,
			state,
			item.Body.Rev,
			item.Text(fields.WorkItemType),
			item.Text(fields.Title, AzureDevOpsLimits.MAX_TITLE_LENGTH),
			item.Text(fields.Description, AzureDevOpsLimits.MAX_DESCRIPTION_LENGTH),
			[.. Split(tags).Take(AzureDevOpsLimits.MAX_TAGS).Select(static tag => AzureDevOpsText.Cut(tag, AzureDevOpsLimits.MAX_TAG_LENGTH))]);
	}

	private async Task<AzureDevOpsUpdateWorkItemResultV1> UpdateAsync(
		AzureDevOpsUpdateWorkItemRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string path = WorkItemPath(request.Project, request.WorkItemId);
		if (request is { Title: null, State: null, Tags: null })
		{
			throw new ArgumentException("An update changes the title, the state or the tags.", nameof(request));
		}

		List<AzureDevOpsPatchOperation> document = [];
		if (request.ExpectedRev is { } revision)
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(revision, nameof(request));
			document.Add(new AzureDevOpsPatchOperation(
				"test", "/rev", JsonSerializer.SerializeToElement(revision, AzureDevOpsJsonContext.Default.Int64)));
		}

		if (request.Title is { } title)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(title, nameof(request));
			document.Add(Operation("add", TITLE_PATH, title));
		}

		if (request.State is { } newState)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(newState, nameof(request));
			document.Add(Operation("add", STATE_PATH, newState));
		}

		if (request.Tags is not null)
		{
			List<string> tags = Tags(request.Tags);

			// The tags that name keys stay, or a later run of a create would not find its item
			AzureDevOpsReply<AzureDevOpsWorkItemReply> current = await Client.GetAsync(
				call, path, AzureDevOpsJsonContext.Default.AzureDevOpsWorkItemReply, cancellationToken).ConfigureAwait(false);
			AzureDevOpsWorkItemFields fields = current.Body.Fields ?? throw AzureDevOpsClient.NoResult(call);
			tags.AddRange(Split(fields.Tags).Where(AzureDevOpsMarker.IsMarker));

			// An add would join the tags to those of the item
			document.Add(Operation("replace", TAGS_PATH, string.Join("; ", tags)));
		}

		AzureDevOpsReply<AzureDevOpsWorkItemReply?> reply = await Client.SendDocumentAsync(
			call, HttpMethod.Patch, path, document, AzureDevOpsJsonContext.Default.AzureDevOpsWorkItemReply, cancellationToken).ConfigureAwait(false);
		AzureDevOpsReply<AzureDevOpsWorkItemReply> item = Written(reply, call);
		(long id, string url, string state) = Named(item, call);

		return new AzureDevOpsUpdateWorkItemResultV1(id, url, state, item.Body.Rev);
	}
}
