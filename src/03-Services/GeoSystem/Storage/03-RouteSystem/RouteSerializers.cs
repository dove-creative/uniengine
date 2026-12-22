using System.Text.Json;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Storage
{
    internal static class RouteSerializers
    {
        // Front --------------------
        // Holds and Routes
        public static readonly IGeoComponentSerializer HoldPin = new DataSerializer<NodeData, PinData>(
            nameof(NodeData.Pin),
            (NodeData node, out PinData pin) =>
            {
                pin = node.Pin ?? default;
                return node.Pin.HasValue;
            },
            (node, pin) => node with { Pin = pin }, WritePin, ReadPin);
        public static readonly IGeoComponentSerializer RouteViews = new DataSerializer<SegmentData, GeoList<ViewData>>(
            nameof(SegmentData.Views),
            (SegmentData segment, out GeoList<ViewData> views) =>
            {
                views = segment.Views ?? default;
                return segment.Views.HasValue;
            },
            (segment, views) => segment with { Views = views },
            (writer, views) => GeoJson.WriteList(writer, views, WriteView),
            element => GeoJson.ReadList(element, ReadView));

        // Tracers
        public static readonly IGeoComponentSerializer TracerRoute = new DataSerializer<TracerData, ulong>(
            nameof(TracerData.Route),
            (TracerData tracer, out ulong route) => (route = tracer.Route) != 0,
            (tracer, id) => tracer with { Route = id }, GeoJson.WriteId, ReadPlace);
        // Whatever rolls on a Segment measures along it, so its basis is not written.
        public static readonly IGeoComponentSerializer TracerSegment = new DataSerializer<TracerData, ulong>(
            nameof(TracerData.Segment),
            (TracerData tracer, out ulong segment) => (segment = tracer.Segment) != 0,
            (tracer, id) => tracer with { Segment = id, LocationBasis = LocationBasis.Segment },
            GeoJson.WriteId, ReadPlace);
        public static readonly IGeoComponentSerializer TracerLocation = new DataSerializer<TracerData, Location>(
            nameof(TracerData.Location),
            (TracerData tracer, out Location location) =>
            {
                location = tracer.Location;
                return tracer.Route != 0 || tracer.Segment != 0;
            },
            (tracer, location) => tracer with { Location = location }, GeoJson.Write, GeoJson.Read<Location>);
        public static readonly IGeoComponentSerializer TracerBasis = new DataSerializer<TracerData, LocationBasis>(
            nameof(TracerData.LocationBasis),
            (TracerData tracer, out LocationBasis basis) =>
            {
                basis = tracer.LocationBasis;
                return tracer.Route != 0;
            },
            (tracer, basis) => tracer with { LocationBasis = basis }, GeoJson.WriteName,
            GeoJson.ReadName<LocationBasis>);
        public static readonly IGeoComponentSerializer TracerWheel =
            new DataSerializer<TracerData, (MoveFailureOption Option, GeoList<int> Turns)>(
                "Wheel", tracer => (tracer.MoveFailureOption, tracer.ReservedRoutes),
                (tracer, wheel) => tracer with { MoveFailureOption = wheel.Option, ReservedRoutes = wheel.Turns },
                WriteWheel, ReadWheel);
        public static readonly IGeoComponentSerializer TracerTransform = new DataSerializer<TracerData, Transform2D>(
            nameof(TracerData.Transform),
            (TracerData tracer, out Transform2D transform) =>
            {
                transform = tracer.Transform ?? default;
                return tracer.Transform.HasValue;
            },
            (tracer, transform) => tracer with { Transform = transform }, GeoJson.Write, GeoJson.Read<Transform2D>);

        // Groups
        public static readonly IGeoComponentSerializer GroupHolds = NavigationSerializers.Members(
            nameof(GroupData.Holds), group => group.Holds, (group, list) => group with { Holds = list });
        public static readonly IGeoComponentSerializer GroupRoutes = NavigationSerializers.Members(
            nameof(GroupData.Routes), group => group.Routes, (group, list) => group with { Routes = list });
        public static readonly IGeoComponentSerializer GroupTracers = NavigationSerializers.Members(
            nameof(GroupData.Tracers), group => group.Tracers, (group, list) => group with { Tracers = list });


        // Content --------------------
        // Pins: { "Node": id }, { "Segment": id, "Location": place }, or { } for a Hold that is pinned to nothing
        private static void WritePin(Utf8JsonWriter writer, PinData pin)
        {
            writer.WriteStartObject();
            if (pin.Node != 0) writer.WriteNumber(nameof(PinData.Node), pin.Node);
            if (pin.Segment != 0)
            {
                writer.WriteNumber(nameof(PinData.Segment), pin.Segment);
                writer.WritePropertyName(nameof(PinData.Location));
                GeoJson.Write(writer, pin.Location);
            }

            writer.WriteEndObject();
        }

        private static PinData ReadPin(JsonElement element)
        {
            var values = GeoJson.ReadObject(element);
            if (values.Count == 0) return default;
            if (values.TryGetValue(nameof(PinData.Node), out var node))
            {
                GeoJson.ReadObject(element, nameof(PinData.Node));
                return new PinData(ReadPlace(node));
            }

            GeoJson.ReadObject(element, nameof(PinData.Segment), nameof(PinData.Location));
            return new PinData(
                ReadPlace(values[nameof(PinData.Segment)]), GeoJson.Read<Location>(values[nameof(PinData.Location)]));
        }

        private static ulong ReadPlace(JsonElement element)
        {
            var id = GeoJson.ReadId(element);
            return id != 0 ? id : throw new JsonException("A place needs the id of what it is on.");
        }

        // Views: [source, isForward] for a whole Segment, or [source, isForward, from, to] for a clip of it
        private static void WriteView(Utf8JsonWriter writer, ViewData view)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(view.Source);
            writer.WriteBooleanValue(view.IsForward);
            if (view.IsClip)
            {
                GeoJson.Write(writer, view.From);
                GeoJson.Write(writer, view.To);
            }

            writer.WriteEndArray();
        }

        private static ViewData ReadView(JsonElement element)
        {
            var values = GeoJson.ReadArray(element);
            if (values.Length != 2 && values.Length != 4) throw new JsonException("A view has two or four values.");

            var (source, isForward) = (GeoJson.ReadId(values[0]), GeoJson.ReadBoolean(values[1]));
            return values.Length == 2 ? new ViewData(source, isForward)
                : new ViewData(source, isForward, GeoJson.Read<Location>(values[2]), GeoJson.Read<Location>(values[3]));
        }

        // Wheels
        private static void WriteWheel(Utf8JsonWriter writer, (MoveFailureOption Option, GeoList<int> Turns) wheel)
        {
            writer.WriteStartObject();
            writer.WriteString(nameof(TracerData.MoveFailureOption), wheel.Option.ToString());
            writer.WritePropertyName(nameof(TracerData.ReservedRoutes));
            GeoJson.WriteList(writer, wheel.Turns, (each, turn) => each.WriteNumberValue(turn));
            writer.WriteEndObject();
        }

        private static (MoveFailureOption, GeoList<int>) ReadWheel(JsonElement element)
        {
            var values = GeoJson.ReadObject(
                element, nameof(TracerData.MoveFailureOption), nameof(TracerData.ReservedRoutes));
            return (GeoJson.ReadName<MoveFailureOption>(values[nameof(TracerData.MoveFailureOption)]),
                GeoJson.ReadList(values[nameof(TracerData.ReservedRoutes)], GeoJson.ReadInteger));
        }
    }
}
