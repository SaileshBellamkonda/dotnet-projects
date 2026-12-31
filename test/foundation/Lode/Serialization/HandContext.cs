// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The hand-written equivalent of a generated context.
/// </summary>
internal sealed class HandContext : LodeSerializerContext
{
	private readonly Dictionary<Type, LodeTypeInfo> _roots = [];

	private readonly LodeTypeInfo<Circle> _circle;
	private readonly LodeTypeInfo<Rect> _rect;
	private readonly LodeTypeInfo<Shape> _shape;
	private readonly LodeTypeInfo<OrderId> _orderId;
	private readonly LodeTypeInfo<Off> _off;
	private readonly LodeTypeInfo<Empty> _empty;
	private readonly LodeTypeInfo<Command> _command;
	private readonly LodeTypeInfo<Dual> _dual;

	/// <summary>Registers the metadata of the test models.</summary>
	/// <param name="options">The options of the context, or null for the defaults.</param>
	public HandContext(LodeSerializerOptions? options = null)
		: base(options)
	{
		_circle = LodeMetadata.CreateObject<Circle>(
			[new("r", () => PrimitiveConverters.Double, c => c.R)],
			v => new Circle(v.Get<double>(0)),
			baseTags: new LodeTag("Circle", "Disc"));
		_rect = LodeMetadata.CreateObject<Rect>(
			[new("w", () => PrimitiveConverters.Double, r => r.W), new("h", () => PrimitiveConverters.Double, r => r.H)],
			v => new Rect(v.Get<double>(0), v.Get<double>(1)),
			baseTags: new LodeTag("Rect"));
		_shape = LodeMetadata.CreatePolymorphic<Shape>(
			[new("Circle", () => _circle, "Disc"), new("Rect", () => _rect)],
			static tag => tag.SequenceEqual("Circle"u8) || tag.SequenceEqual("Disc"u8) ? 0 : tag.SequenceEqual("Rect"u8) ? 1 : -1,
			0);
		_orderId = LodeMetadata.CreateObject<OrderId>(
			[new("value", () => PrimitiveConverters.String, o => o.Value)],
			v => new OrderId(v.Get<string>(0)),
			isNewtype: true,
			new LodeTag("OrderId"));
		_off = LodeMetadata.CreateObject<Off>([], _ => new Off(), baseTags: new LodeTag("Off"));
		_empty = LodeMetadata.CreateObject<Empty>([], _ => new Empty(), baseTags: new LodeTag("Empty"));
		_command = LodeMetadata.CreatePolymorphic<Command>(
			[new("OrderId", () => _orderId), new("Off", () => _off), new("Empty", () => _empty)],
			static tag => tag.SequenceEqual("OrderId"u8) ? 0 : tag.SequenceEqual("Off"u8) ? 1 : tag.SequenceEqual("Empty"u8) ? 2 : -1,
			1);
		_dual = LodeMetadata.CreateObject<Dual>([], _ => new Dual(), baseTags: [new LodeTag("Left"), new LodeTag("Right")]);

		LodeTypeInfo<NoDefault> noDefault = LodeMetadata.CreatePolymorphic<NoDefault>(
			[new("Only", () => LodeMetadata.CreateObject<Only>([new("x", () => PrimitiveConverters.Int32, o => o.X)], v => new Only(v.Get<int>(0)), baseTags: new LodeTag("Only")))],
			static tag => tag.SequenceEqual("Only"u8) ? 0 : -1);
		LodeTypeInfo<Named> named = LodeMetadata.CreatePolymorphic<Named>(
			[new("acme.shapes.Circle", () => LodeMetadata.CreateObject<Dotted>([new("x", () => PrimitiveConverters.Int32, o => o.X)], v => new Dotted(v.Get<int>(0)), baseTags: new LodeTag("acme.shapes.Circle")))],
			static tag => tag.SequenceEqual("acme.shapes.Circle"u8) ? 0 : -1);

		Add(LodeMetadata.CreateObject<Scalars>(
			[
				new("b", () => PrimitiveConverters.Boolean, x => x.B),
				new("i", () => PrimitiveConverters.Int32, x => x.I),
				new("l", () => PrimitiveConverters.Int64, x => x.L),
				new("big", () => PrimitiveConverters.BigInteger, x => x.Big),
				new("m", () => PrimitiveConverters.Decimal, x => x.M),
				new("d", () => PrimitiveConverters.Double, x => x.D),
				new("f", () => PrimitiveConverters.Single, x => x.F),
				new("s", () => PrimitiveConverters.String, x => x.S),
			],
			v => new Scalars(v.Get<bool>(0), v.Get<int>(1), v.Get<long>(2), v.Get<BigInteger>(3), v.Get<decimal>(4), v.Get<double>(5), v.Get<float>(6), v.Get<string>(7))));
		Add(LodeMetadata.CreateObject<Typed>(
			[
				new("data", () => PrimitiveConverters.Bytes, x => x.Data),
				new("at", () => PrimitiveConverters.DateTimeOffset, x => x.At),
				new("day", () => PrimitiveConverters.DateOnly, x => x.Day),
				new("opens", () => PrimitiveConverters.TimeOnly, x => x.Opens),
				new("span", () => PrimitiveConverters.TimeSpan, x => x.Span),
				new("id", () => PrimitiveConverters.Guid, x => x.Id),
				new("host", () => PrimitiveConverters.IPAddress, x => x.Host),
				new("home", () => PrimitiveConverters.Uri, x => x.Home),
			],
			v => new Typed(v.Get<byte[]>(0), v.Get<DateTimeOffset>(1), v.Get<DateOnly>(2), v.Get<TimeOnly>(3), v.Get<TimeSpan>(4), v.Get<Guid>(5), v.Get<System.Net.IPAddress>(6), v.Get<Uri>(7))));
		AddHolder(PrimitiveConverters.Double);
		AddHolder(PrimitiveConverters.Single);
		AddHolder(PrimitiveConverters.Decimal);
		AddHolder(PrimitiveConverters.Int32);
		AddHolder(PrimitiveConverters.Byte);
		AddHolder(PrimitiveConverters.TimeSpan);
		AddHolder(PrimitiveConverters.String);
		AddHolder(_command);
		Add(LodeMetadata.CreateObject<Settings>(
			[
				new("name", () => PrimitiveConverters.String, x => x.Name),
				new("port", () => LodeMetadata.CreateNullable(() => PrimitiveConverters.Int32), x => x.Port, isNullable: true),
				new("retries", () => PrimitiveConverters.Int32, x => x.Retries, hasDefault: true),
			],
			v => new Settings(v.Get<string>(0), v.Get<int?>(1), v.Has(2) ? v.Get<int>(2) : 3)));
		Add(LodeMetadata.CreateObject<Collections>(
			[
				new("a", () => LodeMetadata.CreateList(() => PrimitiveConverters.Int32, l => l.ToArray()), x => x.A),
				new("l", () => LodeMetadata.CreateList(() => PrimitiveConverters.Int32, l => l), x => x.L),
				new("m", () => LodeMetadata.CreateMap(() => PrimitiveConverters.Int32, d => d), x => x.M),
			],
			v => new Collections(v.Get<int[]>(0), v.Get<List<int>>(1), v.Get<Dictionary<string, int>>(2))));
		LodeTypeInfo<Route> route = LodeMetadata.CreateObject<Route>([new("path", () => PrimitiveConverters.String, x => x.Path)], v => new Route(v.Get<string>(0)));
		Add(LodeMetadata.CreateObject<Router>(
			[new("routes", () => LodeMetadata.CreateList(() => route, l => l), x => x.Routes)],
			v => new Router(v.Get<List<Route>>(0))));
		LodeTypeInfo<Color> color = LodeMetadata.CreateEnum<Color>(new("Red", Color.Red), new("DarkBlue", Color.DarkBlue));
		LodeTypeInfo<Mode> modes = LodeMetadata.CreateEnum<Mode>(new("Off", Mode.Off), new("On", Mode.On), new("Enabled", Mode.Enabled));
		AddHolder(modes);
		Add(LodeMetadata.CreateObject<Paint>(
			[
				new("c", () => color, x => x.C),
				new("n", () => LodeMetadata.CreateNullable(() => color), x => x.N, isNullable: true),
				new("l", () => LodeMetadata.CreateList(() => color, l => l), x => x.L),
				new("m", () => LodeMetadata.CreateMap(() => color, d => d), x => x.M),
			],
			v => new Paint(v.Get<Color>(0), v.Get<Color?>(1), v.Get<List<Color>>(2), v.Get<Dictionary<string, Color>>(3))));
		AddHolder(PrimitiveConverters.Char);
		AddHolder(PrimitiveConverters.DateTime);
		AddHolder(LodeMetadata.CreateNullable(() => PrimitiveConverters.DateTime));
		AddHolder(LodeMetadata.CreateList(() => PrimitiveConverters.DateTime, l => l));
		AddHolder(LodeMetadata.CreateSet<HashSet<int>, int>(() => PrimitiveConverters.Int32, l => [.. l]));
		AddHolder(LodeMetadata.CreateSet<ISet<string>, string>(() => PrimitiveConverters.String, l => new HashSet<string>(l)));
		AddHolder(LodeMetadata.CreateSet<HashSet<decimal>, decimal>(() => PrimitiveConverters.Decimal, l => [.. l]));
		AddHolder(LodeMetadata.CreateSet<HashSet<DateTimeOffset>, DateTimeOffset>(() => PrimitiveConverters.DateTimeOffset, l => [.. l]));
		Add(LodeMetadata.CreateObject<Chars>(
			[
				new("c", () => PrimitiveConverters.Char, x => x.C),
				new("n", () => LodeMetadata.CreateNullable(() => PrimitiveConverters.Char), x => x.N, isNullable: true),
				new("l", () => LodeMetadata.CreateList(() => PrimitiveConverters.Char, l => l), x => x.L),
				new("m", () => LodeMetadata.CreateMap(() => PrimitiveConverters.Char, d => d), x => x.M),
			],
			v => new Chars(v.Get<char>(0), v.Get<char?>(1), v.Get<List<char>>(2), v.Get<Dictionary<string, char>>(3))));
		Add(LodeMetadata.CreateObject<Instants>(
			[
				new("a", () => PrimitiveConverters.DateTime, x => x.A),
				new("b", () => LodeMetadata.CreateNullable(() => PrimitiveConverters.DateTime), x => x.B, isNullable: true),
			],
			v => new Instants(v.Get<DateTime>(0), v.Get<DateTime?>(1))));
		Add(LodeMetadata.CreateObject<Sets>(
			[
				new("a", () => LodeMetadata.CreateSet<HashSet<int>, int>(() => PrimitiveConverters.Int32, l => [.. l]), x => x.A),
				new("b", () => LodeMetadata.CreateSet<ISet<string>, string>(() => PrimitiveConverters.String, l => new HashSet<string>(l)), x => x.B),
				new("c", () => LodeMetadata.CreateSet<IReadOnlySet<int>, int>(() => PrimitiveConverters.Int32, l => new HashSet<int>(l)), x => x.C),
			],
			v => new Sets(v.Get<HashSet<int>>(0), v.Get<ISet<string>>(1), v.Get<IReadOnlySet<int>>(2))));
		LodeTypeInfo<Wrap>? wrap = null;
		// The member is read only after the assignment completes.
		wrap = LodeMetadata.CreateObject<Wrap>([new("inner", () => wrap!, x => x.Inner, isNullable: true)], v => new Wrap { Inner = v.Get<Wrap?>(0) }, isNewtype: true, new LodeTag("Wrap"));
		Add(wrap);
		Add(LodeMetadata.CreateObject<Guarded>([new("v", () => PrimitiveConverters.Int32, x => x.V)], v => new Guarded(v.Get<int>(0))));
		Add(_shape);
		Add(_circle);
		Add(_command);
		Add(noDefault);
		Add(named);
		Add(_off);
		Add(_orderId);
		Add(_dual);
		Add(LodeMetadata.CreateObject<Drawing>(
			[new("name", () => PrimitiveConverters.String, x => x.Name), new("shape", () => _shape, x => x.Shape)],
			v => new Drawing(v.Get<string>(0), v.Get<Shape>(1))));
		Add(LodeMetadata.CreateObject<Pair>(
			[new("first", () => _shape, x => x.First), new("second", () => _shape, x => x.Second)],
			v => new Pair(v.Get<Shape>(0), v.Get<Shape>(1))));
		Add(LodeMetadata.CreateObject<UnitSlots>(
			[new("slot", () => _command, x => x.Slot), new("own", () => _off, x => x.Own)],
			v => new UnitSlots(v.Get<Command>(0), v.Get<Off>(1))));
	}

	/// <inheritdoc/>
	public override LodeTypeInfo? GetTypeInfo(Type type)
		=> _roots.GetValueOrDefault(type);

	/// <inheritdoc/>
	protected internal override bool IsRegisteredTag(string tag)
		=> tag is "Circle" or "Disc" or "Rect" or "Wrap" or "OrderId" or "Off" or "Empty" or "Only" or "Left" or "Right" or "acme.shapes.Circle";

	private void Add(LodeTypeInfo info)
		=> _roots.Add(info.Type, info);

	private void AddHolder<T>(LodeTypeInfo<T> value)
		=> Add(LodeMetadata.CreateObject<Holder<T>>([new("v", () => value, x => x.V)], v => new Holder<T>(v.Get<T>(0))));
}
