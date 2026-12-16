// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
	#region The options of a commit

	/// <summary>
	/// Verifies that a commit that asks for a trial through <see cref="CommitRequest.ConfirmDelay"/> tells the gate the confirm time as the caller gave it, with the comment as the text and every other member of the detail empty, and that
	/// a gate that refuses it stops the commit before anything is written.
	/// </summary>
	/// <param name="comment">The comment of the request, or <see langword="null"/> for none.</param>
	/// <param name="expectedText">The text the gate is told: the comment, or the empty text.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData("ticket 42", "ticket 42")]
	public async Task CommitAsync_WithAConfirmDelay_TellsTheGateTheConfirmTime(string? comment, string expectedText)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(new CommitRequest { Comment = comment, ConfirmDelay = TimeSpan.FromSeconds(90) }, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.Commit, write.Kind);
		Assert.Equal(expectedText, write.Text);
		CommitDetail detail = Assert.IsType<CommitDetail>(write.Commit);
		Assert.True(detail.Confirmed);
		Assert.Equal(TimeSpan.FromSeconds(90), detail.ConfirmDelay);
		Assert.Null(detail.Label);
		Assert.False(detail.Replace);
		Assert.Empty(detail.PartialScope);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a commit that asks for nothing beyond a comment shows the gate the comment and no detail: the wait of a request, and a check that applies nothing, are not members of the detail.
	/// </summary>
	/// <param name="comment">The comment of the request, or <see langword="null"/> for none.</param>
	/// <param name="seconds">The wait of the request in seconds, or <see langword="null"/> for the platform's.</param>
	/// <param name="check">Whether the request is a check.</param>
	[Theory]
	[InlineData(null, null, false)]
	[InlineData("ticket 42", null, false)]
	[InlineData("ticket 42", 30, false)]
	[InlineData(null, null, true)]
	public async Task CommitAsync_WithNothingBeyondTheComment_TellsTheGateNoDetail(string? comment, int? seconds, bool check)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		CommitRequest request = new() { Comment = comment, Timeout = seconds is { } wait ? TimeSpan.FromSeconds(wait) : null, Check = check };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(request, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(comment ?? string.Empty, write.Text);
		Assert.Null(write.Commit);
	}

	/// <summary>
	/// Verifies that the commit of a configuration send shows the gate its comment and no detail, and that no other item of the list carries one: the options of a send hold a comment and a wait and nothing else of a commit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACommit_TellsTheGateTheCommentAndNoDetail()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("vyos", _time, writeGate: gate));

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set system host-name lab1"], new ConfigOptions { CommitAfter = true, CommitComment = "c1", SaveAfter = true }, Ct));

		// Assert
		GatedWrite[] writes = [.. Assert.Single(gate.Requests).Writes];
		Assert.Equal([WriteKind.ConfigLine, WriteKind.Commit, WriteKind.Save], writes.Select(static write => write.Kind));
		Assert.Equal("c1", writes[1].Text);
		Assert.All(writes, static write => Assert.Null(write.Commit));
	}

	/// <summary>
	/// Verifies that a commit that a driver builds is asked about with exactly the detail it was given, and that a gate sees the same members when the detail is compared by value: the same names in the same order are equal.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_TellsTheGateTheDetailItWasGiven()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		CommitDetail detail = new() { Label = "nightly", Replace = true, ConfirmDelay = TimeSpan.FromMinutes(5), PartialScope = ["vsys1", "device-and-network"] };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitWithAsync(static (_, _) => ValueTask.FromResult("committed"), "ticket 42", detail, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(new GatedWrite { Kind = WriteKind.Commit, Text = "ticket 42", Commit = new CommitDetail { Label = "nightly", Replace = true, ConfirmDelay = TimeSpan.FromMinutes(5), PartialScope = ["vsys1", "device-and-network"] } }, write);
		Assert.Same(detail, write.Commit);
	}

	/// <summary>
	/// Verifies that a write of every kind but a commit carries no detail: the command, the lines, the configuration-mode command and the raw write leave the member empty.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_ForTheOtherKinds_TellsTheGateNoDetail()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		_ = await session.SendConfigAsync(_lines, new ConfigOptions { ConfigModeCommand = "configure terminal", SaveAfter = true }, Ct);

		// Assert
		GatedWrite[] writes = [.. gate.Requests.SelectMany(static request => request.Writes)];
		Assert.Contains(writes, static write => write.Kind == WriteKind.ConfigModeCommand);
		Assert.Contains(writes, static write => write.Kind == WriteKind.Save);
		Assert.All(writes, static write => Assert.Null(write.Commit));
	}

	/// <summary>
	/// Verifies that an item that holds a detail prints its kind only, and that the detail prints its type name only, so that a gate that logs either never writes a label, a comment or a scope.
	/// </summary>
	[Fact]
	public void ToString_OfAGatedCommitWithADetail_PrintsTheKindOnly()
	{
		// Arrange
		CommitDetail detail = new() { Label = "secret-label", Replace = true, ConfirmDelay = TimeSpan.FromSeconds(30), PartialScope = ["secret-scope"] };
		GatedWrite write = new() { Kind = WriteKind.Commit, Text = "secret-comment", Commit = detail };

		// Act
		string written = write.ToString();
		string writtenDetail = detail.ToString();

		// Assert
		Assert.Equal("GatedWrite { Commit }", written);
		Assert.Equal("CommitDetail", writtenDetail);
		Assert.DoesNotContain("secret", written + writtenDetail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the members of an empty detail and the rules that tie them together: the scope is empty and not <see langword="null"/>, a trial is a trial when it has a time, and two details are equal when every member is equal and
	/// the scopes hold the same names in the same order.
	/// </summary>
	[Fact]
	public void CommitDetail_HasEmptyDefaults_AndComparesByMembers()
	{
		// Arrange
		CommitDetail empty = new();
		CommitDetail timed = new() { ConfirmDelay = TimeSpan.FromSeconds(30) };
		CommitDetail trial = new() { Confirmed = true };
		CommitDetail first = new() { Label = "a", PartialScope = ["x", "y"] };
		CommitDetail same = new() { Label = "a", PartialScope = ["x", "y"] };

		// Act and Assert
		Assert.Null(empty.Label);
		Assert.False(empty.Replace);
		Assert.False(empty.Confirmed);
		Assert.Null(empty.ConfirmDelay);
		Assert.Empty(empty.PartialScope);
		Assert.True(timed.Confirmed);
		Assert.True(trial.Confirmed);
		Assert.Null(trial.ConfirmDelay);
		Assert.Equal(first, same);
		Assert.Equal(first.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(first, new CommitDetail { Label = "a", PartialScope = ["y", "x"] });
		Assert.NotEqual(first, new CommitDetail { Label = "b", PartialScope = ["x", "y"] });
		Assert.NotEqual(first, new CommitDetail { Label = "a", Replace = true, PartialScope = ["x", "y"] });
		Assert.NotEqual(empty, timed);
		Assert.NotEqual(timed, new CommitDetail { ConfirmDelay = TimeSpan.FromSeconds(60) });
		Assert.NotEqual(trial, timed);
		Assert.NotEqual(empty, trial);
		Assert.False(first.Equals(NoDetail));
	}

	/// <summary>
	/// Verifies that a detail that is made with a <see langword="with"/> expression keeps every member that the expression does not name, changes the one it names, and leaves the detail it was made from as it was: the scope that the
	/// expression names is a copy, and a trial stays a trial when only another member changes.
	/// </summary>
	[Fact]
	public void CommitDetail_MadeWithAWithExpression_ChangesOnlyTheMembersItNames()
	{
		// Arrange
		List<string> names = ["x", "y"];
		CommitDetail original = new() { Label = "a", Replace = true, Confirmed = true, ConfirmDelay = TimeSpan.FromSeconds(30), PartialScope = ["x"] };
		CommitDetail trial = new() { Confirmed = true };

		// Act
		CommitDetail relabeled = original with { Label = "b" };
		CommitDetail rescoped = original with { PartialScope = names };
		CommitDetail trialWithALabel = trial with { Label = "a" };
		names.Add("z");

		// Assert
		Assert.Equal(new CommitDetail { Label = "b", Replace = true, Confirmed = true, ConfirmDelay = TimeSpan.FromSeconds(30), PartialScope = ["x"] }, relabeled);
		Assert.Equal(new CommitDetail { Label = "a", Replace = true, Confirmed = true, ConfirmDelay = TimeSpan.FromSeconds(30), PartialScope = ["x", "y"] }, rescoped);
		Assert.Equal(new CommitDetail { Label = "a", Confirmed = true }, trialWithALabel);
		Assert.True(trialWithALabel.Confirmed);
		Assert.Null(trialWithALabel.ConfirmDelay);
		Assert.Equal(new CommitDetail { Label = "a", Replace = true, Confirmed = true, ConfirmDelay = TimeSpan.FromSeconds(30), PartialScope = ["x"] }, original);
	}

	/// <summary>
	/// Verifies that a detail with a confirm time is a trial whatever the caller set for <see cref="CommitDetail.Confirmed"/>: setting the member to <see langword="false"/> next to a confirm time still reads as a trial, and the detail
	/// is equal to the one that did not set it.
	/// </summary>
	[Fact]
	public void CommitDetail_WithAConfirmTimeAndConfirmedFalse_StillReadsAsATrial()
	{
		// Arrange
		CommitDetail detail = new() { Confirmed = false, ConfirmDelay = TimeSpan.FromSeconds(30) };
		CommitDetail withoutTheFlag = new() { ConfirmDelay = TimeSpan.FromSeconds(30) };

		// Act
		bool confirmed = detail.Confirmed;

		// Assert
		Assert.True(confirmed);
		Assert.Equal(withoutTheFlag, detail);
		Assert.Equal(withoutTheFlag.GetHashCode(), detail.GetHashCode());
		Assert.False(new CommitDetail { Confirmed = false }.Confirmed);
	}

	/// <summary>
	/// Verifies that two details differ when their texts differ only in case: the label and the names of the scope are compared by exact text, as the platform spells them.
	/// </summary>
	[Fact]
	public void CommitDetail_ComparesTheLabelAndTheScopeByExactText()
	{
		// Arrange
		CommitDetail lower = new() { Label = "nightly", PartialScope = ["vsys1", "device-and-network"] };

		// Act and Assert
		Assert.NotEqual(lower, new CommitDetail { Label = "Nightly", PartialScope = ["vsys1", "device-and-network"] });
		Assert.NotEqual(lower, new CommitDetail { Label = "nightly", PartialScope = ["VSYS1", "device-and-network"] });
		Assert.NotEqual(lower, new CommitDetail { Label = "nightly", PartialScope = ["vsys1", "Device-And-Network"] });
		Assert.Equal(lower, new CommitDetail { Label = "nightly", PartialScope = ["vsys1", "device-and-network"] });
	}

	/// <summary>
	/// Verifies that a detail copies the scope it is given: a change to the list after it was assigned changes neither the names of the detail, nor its equality, nor its hash code.
	/// </summary>
	[Fact]
	public void CommitDetail_WhenTheListOfTheScopeChangesAfterwards_KeepsTheNamesItWasGiven()
	{
		// Arrange
		List<string> source = ["x", "y"];
		CommitDetail detail = new() { PartialScope = source };
		CommitDetail same = new() { PartialScope = ["x", "y"] };
		int hash = detail.GetHashCode();

		// Act
		source[0] = "changed";
		source.Add("z");

		// Assert
		Assert.Equal(["x", "y"], detail.PartialScope);
		Assert.Equal(same, detail);
		Assert.Equal(hash, detail.GetHashCode());
		Assert.Equal(same.GetHashCode(), detail.GetHashCode());
	}

	/// <summary>
	/// Verifies that the scope of a detail cannot be changed through the object the member returns: it is neither the list the caller gave nor an array nor a list type, and the collection interface it also has refuses a change. An
	/// empty scope, the default and an assigned empty list, is read-only too.
	/// </summary>
	[Fact]
	public void CommitDetail_HasAScopeThatCannotBeChangedThroughTheMember()
	{
		// Arrange
		List<string> source = ["x"];
		CommitDetail given = new() { PartialScope = source };
		CommitDetail empty = new();
		CommitDetail givenEmpty = new() { PartialScope = new List<string>() };

		// Act and Assert
		CommitDetail[] details = [given, empty, givenEmpty];
		foreach (CommitDetail detail in details)
		{
			IReadOnlyList<string> scope = detail.PartialScope;
			Assert.NotSame(source, scope);
			Assert.IsNotAssignableFrom<List<string>>(scope);
			Assert.IsNotType<string[]>(scope);
			IList<string> asList = Assert.IsAssignableFrom<IList<string>>(scope);
			Assert.True(asList.IsReadOnly);
			_ = Assert.Throws<NotSupportedException>(() => asList.Add("z"));
		}

		Assert.Equal(["x"], given.PartialScope);
		Assert.Empty(empty.PartialScope);
		Assert.Empty(givenEmpty.PartialScope);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> scope, and a scope that holds a <see langword="null"/> name, are refused when they are assigned, so that a detail never fails later when it is compared or hashed.
	/// </summary>
	[Fact]
	public void CommitDetail_WithANullScopeOrANullName_IsRefusedWhenTheScopeIsAssigned()
	{
		// Arrange
		string?[] withANullName = ["x", null];

		// Act
		ArgumentNullException nullScope = Assert.Throws<ArgumentNullException>(static () => new CommitDetail { PartialScope = null! });
		ArgumentNullException nullName = Assert.Throws<ArgumentNullException>(() => new CommitDetail { PartialScope = withANullName! });

		// Assert
		Assert.Equal("value", nullScope.ParamName);
		Assert.Equal(nameof(CommitDetail.PartialScope), nullName.ParamName);
		_ = Assert.Throws<ArgumentNullException>(static () => new CommitDetail() with { PartialScope = null! });
	}

	private static CommitDetail? NoDetail => null;

	#endregion
}
