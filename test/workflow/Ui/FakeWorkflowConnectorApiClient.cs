// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Stands in for the connector routes: answers what a test sets and records the calls.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed by a protected property of the public test base.")]
public sealed class FakeWorkflowConnectorApiClient : IWorkflowConnectorApiClient
{
	/// <summary>Gets the calls made, one text for each.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets what an operation waits for before it answers, by the operation of <see cref="Calls"/>.</summary>
	public Dictionary<string, Task> Gates { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets the answer of the list.</summary>
	public ApiResponse<IReadOnlyList<WorkflowConnectorResponse>> ListResponse { get; set; } = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowConnectorResponse>>([]);

	/// <summary>Gets or sets an answer the list waits for instead of <see cref="ListResponse"/>.</summary>
	public Task<ApiResponse<IReadOnlyList<WorkflowConnectorResponse>>>? ListPending { get; set; }

	/// <summary>Gets or sets the answer of a read of one version.</summary>
	public ApiResponse<WorkflowConnectorDetailResponse> GetResponse { get; set; } = FakeWorkflowApiClient.NotFound<WorkflowConnectorDetailResponse>();

	/// <summary>Gets or sets the answer of a check.</summary>
	public ApiResponse<WorkflowConnectorValidationResponse> ValidateResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new WorkflowConnectorValidationResponse());

	/// <summary>Gets or sets the answer of an import.</summary>
	public ApiResponse<WorkflowConnectorImportResponse> ImportResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new WorkflowConnectorImportResponse());

	/// <summary>Gets or sets the answer of a publication, a retirement and a block.</summary>
	public ApiResponse<WorkflowConnectorResponse> WriteResponse { get; set; } = FakeWorkflowApiClient.Ok(Sample("crm", 1));

	/// <summary>Gets or sets the answer of a test run.</summary>
	public ApiResponse<StartWorkflowResponse> TestResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new StartWorkflowResponse { InstanceId = "test-1", ExecutionId = "e-1" });

	/// <summary>Gets the last document sent to a check or a publication.</summary>
	public string? LastDocument { get; private set; }

	/// <summary>Gets the text of the last imported file.</summary>
	public string? LastImport { get; private set; }

	/// <summary>Gets the operation patterns of the last import.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<string> LastOperations { get; } = [];

	/// <summary>Gets the last test request.</summary>
	public TestWorkflowConnectorRequest? LastTest { get; private set; }

	/// <summary>Builds a version as the API lists it.</summary>
	public static WorkflowConnectorResponse Sample(string name, int version, string status = "Active") => new()
	{
		Name = name,
		Version = version,
		Status = status,
		Sha256 = new string('a', 64),
		CreatedAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
		CreatedBy = "ada",
		UpdatedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc),
		UpdatedBy = "grace",
	};

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowConnectorResponse>>> ListConnectorsAsync(string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add($"list:{taskHub}");
		return ListPending ?? Task.FromResult(ListResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorDetailResponse>> GetConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default)
		=> Answer($"get:{taskHub}:{name}:{version}", GetResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorValidationResponse>> ValidateConnectorAsync(string taskHub, string document, CancellationToken cancellationToken = default)
	{
		LastDocument = document;
		return Answer($"validate:{taskHub}", ValidateResponse);
	}

	/// <inheritdoc/>
	public async Task<ApiResponse<WorkflowConnectorImportResponse>> ImportConnectorAsync(string taskHub, string name, Stream description, int? version = null,
		IEnumerable<string>? operations = null, CancellationToken cancellationToken = default)
	{
		using StreamReader reader = new(description);
		LastImport = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
		LastOperations.Clear();
		LastOperations.AddRange(operations ?? []);
		return await Answer($"import:{taskHub}:{name}:{version}", ImportResponse).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorResponse>> PublishConnectorAsync(string taskHub, string name, string document, CancellationToken cancellationToken = default)
	{
		LastDocument = document;
		return Answer($"publish:{taskHub}:{name}", WriteResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorResponse>> RetireConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default)
		=> Answer($"retire:{taskHub}:{name}:{version}", WriteResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowConnectorResponse>> BlockConnectorAsync(string taskHub, string name, int version, CancellationToken cancellationToken = default)
		=> Answer($"block:{taskHub}:{name}:{version}", WriteResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<StartWorkflowResponse>> TestConnectorAsync(string taskHub, string name, int version, string operation, TestWorkflowConnectorRequest request, CancellationToken cancellationToken = default)
	{
		LastTest = request;
		return Answer($"test:{taskHub}:{name}:{version}:{operation}", TestResponse);
	}

	private async Task<T> Answer<T>(string call, T answer)
	{
		Calls.Add(call);

		if (Gates.TryGetValue(call.Split(':')[0], out Task? gate))
		{
			await gate.ConfigureAwait(false);
		}

		return answer;
	}
}
