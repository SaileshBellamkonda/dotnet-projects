// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowConnectorStore"/> and <see cref="IWorkflowConnectorPublishingStore"/>: a version kept
/// byte for byte and never changed, a status that only moves forward, and hubs that see their own connectors only.
/// Skipped for a store without the facet.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	private const string CONNECTOR_PUBLISHER = "ann";

	/// <summary>Gets what publishes the connectors that the cases read through <see cref="Store"/>.</summary>
	/// <value>
	/// <see cref="Store"/> itself, or <see langword="null"/> when it cannot publish. A provider whose store only reads
	/// returns the store behind it.
	/// </value>
	protected virtual IWorkflowConnectorPublishingStore? ConnectorPublisher => Store as IWorkflowConnectorPublishingStore;

	/// <summary>A published version is read back as it was given, with who published it and the hash of its document.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetConnectorAsync_AfterPublishing_ReturnsTheDocumentByteForByte()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		// A byte order mark, both line endings, trailing blanks, an escape, and characters of two, three and four bytes.
		const string document = "\uFEFF{ \"b\": 1,\r\n\t\"a\": \"\\u0041 \u00e9 \u20ac \U0001F600\",\n  \"a\": 2 }  \n\n";

		WorkflowConnectorVersion published = await PublishAsync(publisher, Publication("crm", 3, document)).ConfigureAwait(false);
		WorkflowConnectorVersion read = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(store, "crm", 3).ConfigureAwait(false));

		Assert.Equal(document, read.Document);
		Assert.Equal("crm", read.Name);
		Assert.Equal(3, read.Version);
		Assert.Equal(WorkflowConnectorStatus.Active, read.Status);
		Assert.Equal(WorkflowConnectorVersion.ComputeSha256(document), read.Sha256);
		Assert.Equal(CONNECTOR_PUBLISHER, read.CreatedBy);
		Assert.Equal(CONNECTOR_PUBLISHER, read.UpdatedBy);
		Assert.Equal(read.CreatedAt, read.UpdatedAt);
		Assert.Equal(DateTimeKind.Utc, read.CreatedAt.Kind);
		Assert.Null(published.Document);
		Assert.Equal(read with { Document = null }, published);
	}

	/// <summary>The document is left out for a caller that names the hash it holds, and only then.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetConnectorAsync_WithTheKnownHash_LeavesTheDocumentOut()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		// The hash of "abc" is the first example of the SHA-256 specification, FIPS 180-4.
		const string abcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
		await PublishAsync(publisher, Publication("crm", 1, "abc")).ConfigureAwait(false);

		WorkflowConnectorVersion known = Assert.IsType<WorkflowConnectorVersion>(
			await GetAsync(store, "crm", 1, abcSha256).ConfigureAwait(false));
		WorkflowConnectorVersion other = Assert.IsType<WorkflowConnectorVersion>(
			await GetAsync(store, "crm", 1, WorkflowConnectorVersion.ComputeSha256("abd")).ConfigureAwait(false));

		Assert.Null(known.Document);
		Assert.Equal(abcSha256, known.Sha256);
		Assert.Equal(WorkflowConnectorStatus.Active, known.Status);
		Assert.Equal("abc", other.Document);
	}

	/// <summary>A version the hub does not have reads as nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetConnectorAsync_WhenTheHubHasNoSuchVersion_ReturnsNull()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);

		Assert.Null(await GetAsync(store, "crm", 2).ConfigureAwait(false));
		Assert.Null(await GetAsync(store, "CRM", 1).ConfigureAwait(false));
		Assert.Null(await GetAsync(store, "other", 1).ConfigureAwait(false));
	}

	/// <summary>The list holds every version, ordered by name by ordinal and then by version number, without documents.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListConnectorsAsync_ReturnsEveryVersionWithoutItsDocument()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		Assert.Empty(await ListAsync(store).ConfigureAwait(false));
		foreach ((string name, int version) in new[] { ("b", 1), ("a_1", 1), ("a", 10), ("B", 1), ("a-1", 1), ("a", 2) })
		{
			await PublishAsync(publisher, Publication(name, version)).ConfigureAwait(false);
		}

		await SetStatusAsync(publisher, "b", 1, WorkflowConnectorStatus.Blocked).ConfigureAwait(false);

		IReadOnlyList<WorkflowConnectorVersion> listed = await ListAsync(store).ConfigureAwait(false);

		Assert.Equal(
			[("B", 1), ("a", 2), ("a", 10), ("a-1", 1), ("a_1", 1), ("b", 1)],
			listed.Select(version => (version.Name, version.Version)));
		Assert.All(listed, version => Assert.Null(version.Document));
		Assert.Equal(WorkflowConnectorStatus.Blocked, listed[^1].Status);
		Assert.Equal(WorkflowConnectorVersion.ComputeSha256(Publication("b", 1).Document), listed[^1].Sha256);
	}

	/// <summary>A name and version the hub holds cannot be published again, in any status, and stays as it was.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_WhenTheVersionExists_IsRefused_AndChangesNothing()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		await PublishAsync(publisher, Publication("crm", 1, "first")).ConfigureAwait(false);

		foreach (WorkflowConnectorStatus status in Enum.GetValues<WorkflowConnectorStatus>())
		{
			await SetStatusAsync(publisher, "crm", 1, status).ConfigureAwait(false);

			await Assert.ThrowsAsync<WorkflowConnectorAlreadyExistsException>(
				() => PublishAsync(publisher, Publication("crm", 1, "second"))).ConfigureAwait(false);

			WorkflowConnectorVersion kept = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));
			Assert.Equal("first", kept.Document);
			Assert.Equal(status, kept.Status);
		}

		// Another version, and the same version of another name, are new.
		await PublishAsync(publisher, Publication("crm", 2)).ConfigureAwait(false);
		await PublishAsync(publisher, Publication("erp", 1)).ConfigureAwait(false);
	}

	/// <summary>Of publishers of one version at once, one succeeds and the others are told it exists.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_OfOneVersionAtOnce_KeepsOne()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();

		(string Document, bool Published)[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
		{
			string document = $"publisher {i}";
			try
			{
				await PublishAsync(publisher, Publication("crm", 1, document)).ConfigureAwait(false);
				return (document, true);
			}
			catch (WorkflowConnectorAlreadyExistsException)
			{
				return (document, false);
			}
		}, TestContext.Current.CancellationToken))).ConfigureAwait(false);

		(string winner, _) = Assert.Single(results, result => result.Published);
		WorkflowConnectorVersion kept = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(publisher, "crm", 1).ConfigureAwait(false));
		Assert.Equal(winner, kept.Document);
	}

	/// <summary>A publication that the limits find fault with is refused, and one at a limit is kept.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_RefusesWhatTheLimitsFindFaultWith()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();
		string longestName = new('n', WorkflowConnectorLimits.MAX_NAME_LENGTH);
		string largest = new('d', WorkflowConnectorLimits.MAX_DOCUMENT_BYTES);
		WorkflowConnectorPublication[] refused =
		[
			Publication("", 1),
			Publication(longestName + "n", 1),
			Publication("a/b", 1),
			Publication("a.b", 1),
			Publication("caf\u00e9", 1),
			Publication("crm", 0),
			Publication("crm", 1, ""),
			Publication("crm", 1, largest + "d"),
			// Two bytes each, so half as many characters are one byte too many.
			Publication("crm", 1, new string('\u00e9', (WorkflowConnectorLimits.MAX_DOCUMENT_BYTES / 2) + 1)),
			// Neither can be kept as it is: a database keeps no zero character, and a lone surrogate has no bytes.
			Publication("crm", 1, "a\0b"),
			Publication("crm", 1, "a\uD800b"),
			Publication("crm", 1) with { StepCount = -1 },
			Publication("crm", 1) with { SchemaBytes = -1 },
		];

		foreach (WorkflowConnectorPublication publication in refused)
		{
			await Assert.ThrowsAsync<ArgumentException>(() => PublishAsync(publisher, publication)).ConfigureAwait(false);
		}

		Assert.Empty(await ListAsync(publisher).ConfigureAwait(false));

		await PublishAsync(publisher, Publication(longestName, int.MaxValue, largest)).ConfigureAwait(false);

		WorkflowConnectorVersion kept = Assert.IsType<WorkflowConnectorVersion>(
			await GetAsync(publisher, longestName, int.MaxValue).ConfigureAwait(false));
		Assert.Equal(largest, kept.Document);
	}

	/// <summary>A publication with no publisher named is kept, and an empty name is not recorded as one.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishConnectorAsync_WithoutAnActor_RecordsNoEmptyName()
	{
		IWorkflowConnectorPublishingStore publisher = RequireConnectorPublisher();

		WorkflowConnectorVersion unnamed = await publisher.PublishConnectorAsync(Publication("crm", 1), actor: null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowConnectorVersion empty = await publisher.PublishConnectorAsync(Publication("crm", 2), actor: "", TestContext.Current.CancellationToken).ConfigureAwait(false);

		// A store names nobody, or what it records in place of a name, such as the database login.
		Assert.NotEqual("", unnamed.CreatedBy);
		Assert.NotEqual("", empty.CreatedBy);
		Assert.Equal(unnamed.CreatedBy, empty.CreatedBy);
	}

	/// <summary>A hub reads its own connectors only, and another may hold the same name and version.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetConnectorAsync_OfAnotherHub_ReturnsNothing()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		await PublishAsync(publisher, Publication("crm", 1, "of the first hub") with { StepCount = 1, MaxActiveSteps = 1 }).ConfigureAwait(false);
		IWorkflowStore otherStore = await factory.CreateStoreAsync($"conformance-{Guid.NewGuid():N}", TestContext.Current.CancellationToken).ConfigureAwait(false);
		try
		{
			await otherStore.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			IWorkflowConnectorStore other = Assert.IsAssignableFrom<IWorkflowConnectorStore>(otherStore);

			Assert.Empty(await ListAsync(other).ConfigureAwait(false));
			Assert.Null(await GetAsync(other, "crm", 1).ConfigureAwait(false));
			if (other is IWorkflowConnectorPublishingStore otherPublisher)
			{
				Assert.Null(await SetStatusAsync(otherPublisher, "crm", 1, WorkflowConnectorStatus.Blocked).ConfigureAwait(false));

				// The same version, and a limit that the connectors of the first hub do not count against.
				await PublishAsync(otherPublisher, Publication("crm", 1, "of the second hub") with { StepCount = 1, MaxActiveSteps = 1 }).ConfigureAwait(false);
			}

			WorkflowConnectorVersion own = Assert.IsType<WorkflowConnectorVersion>(await GetAsync(store, "crm", 1).ConfigureAwait(false));
			Assert.Equal("of the first hub", own.Document);
			Assert.Equal(WorkflowConnectorStatus.Active, own.Status);
		}
		finally
		{
			await otherStore.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
			if (otherStore is IAsyncDisposable disposable)
			{
				await disposable.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Deleting a hub deletes its connectors, so that a later hub of the same name starts with none.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAsync_OfTheHub_DeletesItsConnectors()
	{
		(IWorkflowConnectorStore store, IWorkflowConnectorPublishingStore publisher) = RequireConnectorStores();
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);
		await PublishAsync(publisher, Publication("crm", 2)).ConfigureAwait(false);
		await SetStatusAsync(publisher, "crm", 2, WorkflowConnectorStatus.Blocked).ConfigureAwait(false);

		await Store.DeleteAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await Store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Empty(await ListAsync(store).ConfigureAwait(false));
		Assert.Null(await GetAsync(store, "crm", 1).ConfigureAwait(false));
		await PublishAsync(publisher, Publication("crm", 1)).ConfigureAwait(false);
	}

	private (IWorkflowConnectorStore Store, IWorkflowConnectorPublishingStore Publisher) RequireConnectorStores()
	{
		Assert.SkipWhen(Store is not IWorkflowConnectorStore, "The store does not implement IWorkflowConnectorStore.");
		return ((IWorkflowConnectorStore)Store, RequireConnectorPublisher());
	}

	private IWorkflowConnectorPublishingStore RequireConnectorPublisher()
	{
		IWorkflowConnectorPublishingStore? publisher = ConnectorPublisher;
		Assert.SkipWhen(publisher is null, "The store does not implement IWorkflowConnectorPublishingStore.");
		return publisher!;
	}

	/// <summary>A publication with room for it: one step, no schema, and maxima that no case reaches.</summary>
	private static WorkflowConnectorPublication Publication(string name, int version, string document = """{"format":1}""")
		=> new()
		{
			Name = name,
			Version = version,
			Document = document,
			StepCount = 1,
			SchemaBytes = 0,
			MaxActiveSteps = int.MaxValue,
			MaxActiveSchemaBytes = int.MaxValue,
		};

	private static Task<WorkflowConnectorVersion> PublishAsync(IWorkflowConnectorPublishingStore publisher, WorkflowConnectorPublication publication)
		=> publisher.PublishConnectorAsync(publication, CONNECTOR_PUBLISHER, TestContext.Current.CancellationToken);

	private static Task<WorkflowConnectorVersion?> GetAsync(IWorkflowConnectorStore store, string name, int version, string? knownSha256 = null)
		=> store.GetConnectorAsync(name, version, knownSha256, TestContext.Current.CancellationToken);

	private static Task<IReadOnlyList<WorkflowConnectorVersion>> ListAsync(IWorkflowConnectorStore store)
		=> store.ListConnectorsAsync(TestContext.Current.CancellationToken);

	private static Task<WorkflowConnectorVersion?> SetStatusAsync(IWorkflowConnectorPublishingStore publisher, string name, int version, WorkflowConnectorStatus status, string? actor = "bob")
		=> publisher.SetConnectorStatusAsync(name, version, status, actor, TestContext.Current.CancellationToken);
}
