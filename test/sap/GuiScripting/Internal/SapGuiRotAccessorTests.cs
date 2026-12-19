// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices.ComTypes;

using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiRotAccessor"/>: lookups against the real Running Object Table of the machine, and the scan over a managed stand-in of it; they need no SAP GUI.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiRotAccessorTests
{
	private const string UNREGISTERED_NAME = "GoldBull.Sap.GuiScripting.Tests.NotRegistered";

	/// <summary>
	/// Verifies that a name that no running object has returns <see langword="null"/>.
	/// </summary>
	[Fact]
	public void TryGetObject_NameNotRegistered_ReturnsNull()
	{
		// Arrange
		SapGuiRotAccessor accessor = new();

		// Act
		object? found = accessor.TryGetObject(UNREGISTERED_NAME);

		// Assert
		Assert.Null(found);
	}

	/// <summary>
	/// Verifies that lookups on several threads at once do not invalidate each other: the ROT and its monikers are shared per COM identity, so a final release on one thread
	/// would break a lookup that another thread is running.
	/// </summary>
	[Fact]
	public async Task TryGetObject_ConcurrentLookups_DoNotInvalidateEachOther()
	{
		// Arrange
		SapGuiRotAccessor accessor = new();
		const int threads = 8;
		const int lookups = 40;

		// Act
		object?[][] results = await Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Run(
			() =>
			{
				object?[] found = new object?[lookups];
				for (int index = 0; index < lookups; index++)
				{
					found[index] = accessor.TryGetObject(UNREGISTERED_NAME);
				}

				return found;
			},
			TestContext.Current.CancellationToken)));

		// Assert
		Assert.All(results, static found => Assert.All(found, Assert.Null));
	}

	/// <summary>
	/// Verifies the argument check.
	/// </summary>
	[Fact]
	public void TryGetObject_BlankName_Throws() => Assert.ThrowsAny<ArgumentException>(static () => new SapGuiRotAccessor().TryGetObject(" "));

	/// <summary>
	/// Verifies that a stale entry, whose display name cannot be read any more, does not hide the entries after it.
	/// </summary>
	[Fact]
	public void FindRunningObject_FirstMonikerIsStale_FindsTheNextOne()
	{
		// Arrange
		object running = new();
		StubRunningObjectTable table = new(running);
		StubEnumMoniker enumerator = new(new StubMoniker(null), new StubMoniker("!SAPGUI"));

		// Act
		object? found = SapGuiRotAccessor.FindRunningObject(table, null!, enumerator, "SAPGUI");

		// Assert
		Assert.Same(running, found);
	}

	private sealed class StubRunningObjectTable(object running) : IRunningObjectTable
	{
		public int GetObject(IMoniker pmkObjectName, out object ppunkObject)
		{
			ppunkObject = running;
			return 0;
		}

		public void EnumRunning(out IEnumMoniker ppenumMoniker) => throw new NotSupportedException();

		public int GetTimeOfLastChange(IMoniker pmkObjectName, out FILETIME pfiletime) => throw new NotSupportedException();

		public int IsRunning(IMoniker pmkObjectName) => throw new NotSupportedException();

		public void NoteChangeTime(int dwRegister, ref FILETIME pfiletime) => throw new NotSupportedException();

		public int Register(int grfFlags, object punkObject, IMoniker pmkObjectName) => throw new NotSupportedException();

		public void Revoke(int dwRegister) => throw new NotSupportedException();
	}

	private sealed class StubEnumMoniker(params IMoniker[] monikers) : IEnumMoniker
	{
		private int _next;

		public int Next(int celt, IMoniker[] rgelt, IntPtr pceltFetched)
		{
			if (_next >= monikers.Length)
			{
				return 1;
			}

			rgelt[0] = monikers[_next++];
			return 0;
		}

		public void Clone(out IEnumMoniker ppenum) => throw new NotSupportedException();

		public void Reset() => throw new NotSupportedException();

		public int Skip(int celt) => throw new NotSupportedException();
	}

	// A null name stands for a stale entry: reading it fails as it does for an object whose process is gone.
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The stand-in raises what the real table raises for a stale entry.")]
	private sealed class StubMoniker(string? name) : IMoniker
	{
		public void GetDisplayName(IBindCtx pbc, IMoniker? pmkToLeft, out string ppszDisplayName) =>
			ppszDisplayName = name ?? throw new COMException("The object is no longer running.");

		public void BindToObject(IBindCtx pbc, IMoniker? pmkToLeft, ref Guid riidResult, out object ppvResult) => throw new NotSupportedException();

		public void BindToStorage(IBindCtx pbc, IMoniker? pmkToLeft, ref Guid riid, out object ppvObj) => throw new NotSupportedException();

		public void CommonPrefixWith(IMoniker pmkOther, out IMoniker? ppmkPrefix) => throw new NotSupportedException();

		public void ComposeWith(IMoniker pmkRight, bool fOnlyIfNotGeneric, out IMoniker? ppmkComposite) => throw new NotSupportedException();

		public void Enum(bool fForward, out IEnumMoniker? ppenumMoniker) => throw new NotSupportedException();

		public void GetClassID(out Guid pClassID) => throw new NotSupportedException();

		public void GetSizeMax(out long pcbSize) => throw new NotSupportedException();

		public void GetTimeOfLastChange(IBindCtx pbc, IMoniker? pmkToLeft, out FILETIME pFileTime) => throw new NotSupportedException();

		public void Hash(out int pdwHash) => throw new NotSupportedException();

		public void Inverse(out IMoniker ppmk) => throw new NotSupportedException();

		public int IsDirty() => throw new NotSupportedException();

		public int IsEqual(IMoniker pmkOtherMoniker) => throw new NotSupportedException();

		public int IsRunning(IBindCtx pbc, IMoniker? pmkToLeft, IMoniker? pmkNewlyRunning) => throw new NotSupportedException();

		public int IsSystemMoniker(out int pdwMksys) => throw new NotSupportedException();

		public void Load(IStream pStm) => throw new NotSupportedException();

		public void ParseDisplayName(IBindCtx pbc, IMoniker pmkToLeft, string pszDisplayName, out int pchEaten, out IMoniker ppmkOut) => throw new NotSupportedException();

		public void Reduce(IBindCtx pbc, int dwReduceHowFar, ref IMoniker? ppmkToLeft, out IMoniker? ppmkReduced) => throw new NotSupportedException();

		public void RelativePathTo(IMoniker pmkOther, out IMoniker? ppmkRelPathTo) => throw new NotSupportedException();

		public void Save(IStream pStm, bool fClearDirty) => throw new NotSupportedException();
	}
}
