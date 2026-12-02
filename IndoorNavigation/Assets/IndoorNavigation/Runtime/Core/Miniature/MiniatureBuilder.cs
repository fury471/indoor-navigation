using System;
using System.Collections.Generic;
using System.Globalization;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Routing;
using IndoorNavigation.Core.Venue;

namespace IndoorNavigation.Core.Miniature
{
    /// <summary>The colour groups of the miniature; the renderer gives each one material.</summary>
    public enum MiniaturePart
    {
        Slab,
        SlabEdge,
        Space,
        DemoSpace,
        Corridor,
        Lift,
        Stairs,
        WallSideLight,
        WallSideDark,
        WallTop,

        /// <summary>Walls outside the demo zone: low and in one light grey, so they set the scene without clutter.</summary>
        WallQuiet,

        /// <summary>The white band under the route, as the 2D map's casing (build 21).</summary>
        RouteCasing,
        Route,
        You,
        Destination,
    }

    /// <summary>Triangles of one colour, in world metres (x right, y up, z = minus the plan's z).</summary>
    public sealed class MeshPart
    {
        public List<float> Positions { get; } = new List<float>();
        public List<int> Indices { get; } = new List<int>();
        public int VertexCount => Positions.Count / 3;

        public int Vertex(double x, double y, double z)
        {
            Positions.Add((float)x);
            Positions.Add((float)y);
            Positions.Add((float)z);
            return VertexCount - 1;
        }

        public void Triangle(int a, int b, int c)
        {
            Indices.Add(a);
            Indices.Add(b);
            Indices.Add(c);
        }

        public void Quad(int a, int b, int c, int d)
        {
            Triangle(a, b, c);
            Triangle(a, c, d);
        }
    }

    /// <summary>A text placed in the miniature, for the screen to draw over it.</summary>
    public sealed class MiniatureLabel
    {
        public MiniatureLabel(string text, double x, double y, double z, bool strong)
        {
            Text = text;
            X = x;
            Y = y;
            Z = z;
            Strong = strong;
        }

        public string Text { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public bool Strong { get; }
    }

    /// <summary>Everything the 3D view (screen D) draws, independent of any engine.</summary>
    public sealed class MiniatureModel
    {
        public Dictionary<MiniaturePart, MeshPart> Parts { get; } = new Dictionary<MiniaturePart, MeshPart>();
        public List<MiniatureLabel> Labels { get; } = new List<MiniatureLabel>();

        /// <summary>The floors shown, lowest first, with the height each is drawn at.</summary>
        public List<(int Floor, double Elevation)> Floors { get; } = new List<(int, double)>();

        public double MinX { get; internal set; } = double.MaxValue;
        public double MinY { get; internal set; } = double.MaxValue;
        public double MinZ { get; internal set; } = double.MaxValue;
        public double MaxX { get; internal set; } = double.MinValue;
        public double MaxY { get; internal set; } = double.MinValue;
        public double MaxZ { get; internal set; } = double.MinValue;

        public double CentreX => (MinX + MaxX) / 2;
        public double CentreY => (MinY + MaxY) / 2;
        public double CentreZ => (MinZ + MaxZ) / 2;

        /// <summary>Half the diagonal of everything drawn: how far the camera must stand back.</summary>
        public double Radius =>
            Math.Sqrt(((MaxX - MinX) * (MaxX - MinX)) + ((MaxY - MinY) * (MaxY - MinY)) + ((MaxZ - MinZ) * (MaxZ - MinZ))) / 2;

        /// <summary>
        /// What the camera frames at first: the route, you and the destination with some
        /// surroundings, so the route is not lost in a plan of the whole floor. Without a route,
        /// everything drawn.
        /// </summary>
        public double FocusX { get; internal set; }
        public double FocusY { get; internal set; }
        public double FocusZ { get; internal set; }
        public double FocusRadius { get; internal set; }

        /// <summary>Where north points on the user's floor plan, degrees clockwise from up (the 2D map turns by it).</summary>
        public double NorthDegrees { get; internal set; }

        public MeshPart Part(MiniaturePart part)
        {
            if (!Parts.TryGetValue(part, out MeshPart mesh))
            {
                mesh = new MeshPart();
                Parts.Add(part, mesh);
            }

            return mesh;
        }

        internal void Grow(double x, double y, double z)
        {
            MinX = Math.Min(MinX, x);
            MinY = Math.Min(MinY, y);
            MinZ = Math.Min(MinZ, z);
            MaxX = Math.Max(MaxX, x);
            MaxY = Math.Max(MaxY, y);
            MaxZ = Math.Max(MaxZ, z);
        }
    }

    /// <summary>
    /// Builds the miniature of screen D from the same floor plans and route the 2D map draws
    /// (decision record 8: one geometry, two views). Floors are stacked apart (an exploded view),
    /// so a route that changes floor can be followed up the stairs.
    /// <para>Build 21 (Fury: "simple, neat and unified"): each floor is its 2D plan laid flat on a slab
    /// cut to the building's footprint, in the 2D map's colours, with walls as flat lines rather than
    /// low boxes; the route has the 2D map's white casing. Only the floors the route walks on, and
    /// yours, are shown: a floor the lift or stairs only pass through is left out, as floors that do not
    /// matter are hidden in third-person indoor maps (Burigat, Chittaro and Sioni 2017, IEEE THMS).
    /// Stacked floors stay together in one view, which helps people relate the floors (Li and Giudice
    /// 2013, MapInteract). A floor without a plan is a plain slab around its route nodes.</para>
    /// </summary>
    public static class MiniatureBuilder
    {
        public const double WallHeight = 0.6;   // the height the camera frames above a floor
        public const double WallThickness = 0.12;
        public const double FloorGap = 12.0;
        public const double SlabDepth = 0.5;
        public const double RouteWidth = 0.8;
        public const double CasingWidth = 1.3;
        public const double RouteLift = 0.25;
        public const double MarkerRadius = 0.7;

        /// <summary>
        /// The floor's flat layers, bottom to top (metres above the slab's top), so no two coloured surfaces lie
        /// in one plane, which would flicker as the view moves (build 32 widened the steps):
        /// corridors, rooms, rooms inside rooms (a step per level, up to <see cref="MaxNesting"/>), stair
        /// lines, grey walls, dark walls; the route lies above them all (<see cref="RouteLift"/>).
        /// </summary>
        public const double CorridorLift = 0.02;
        public const double SpaceLift = 0.04;
        public const double NestedLift = 0.012;
        public const int MaxNesting = 2;
        public const double StairLineLift = 0.08;
        public const double QuietWallLift = 0.09;
        public const double WallLift = 0.10;

        public static MiniatureModel Build(VenuePackage venue, Route route, PlanPose? you, int userFloor, int? destinationFloor = null)
        {
            var model = new MiniatureModel();
            if (venue == null) return model;

            // Your floor, the floors the route walks on and the destination's; not the ones it only rides past.
            var floors = new SortedSet<int> { userFloor };
            if (route != null)
            {
                for (int i = 0; i < route.Nodes.Count; i++)
                {
                    GraphNode node = route.Nodes[i];
                    bool walked = i == 0 || i == route.Nodes.Count - 1
                        || route.Nodes[i - 1].Floor == node.Floor || route.Nodes[i + 1].Floor == node.Floor;
                    if (walked) floors.Add(node.Floor);
                }
            }

            if (destinationFloor.HasValue) floors.Add(destinationFloor.Value);

            int level = 0;
            foreach (int floor in floors)
            {
                double y = level++ * FloorGap;
                model.Floors.Add((floor, y));
                FloorPlan plan = venue.PlanOf(floor);
                if (plan != null) AddPlan(model, plan, y);
                else AddUnmappedSlab(model, venue, route, floor, y);

                string name = plan?.Name ?? "Floor " + floor.ToString(CultureInfo.InvariantCulture);
                string text = floor == userFloor ? name + " · you" : plan == null ? name + " · not mapped yet" : name;
                (double lx, double lz) = LabelAnchor(venue, route, you, plan, floor);
                model.Labels.Add(new MiniatureLabel(text, lx, y + 0.5, -lz, floor == userFloor));
            }

            if (route != null) AddRoute(model, route, model.Floors);
            if (you.HasValue && TryElevation(model, you.Value.Floor, out double youY))
            {
                AddMarker(model.Part(MiniaturePart.You), model, you.Value.X, youY, you.Value.Z, MarkerRadius, 1.6);
            }

            if (route != null && TryElevation(model, route.End.Floor, out double endY))
            {
                AddMarker(model.Part(MiniaturePart.Destination), model, route.End.X, endY, route.End.Z, MarkerRadius, 2.4);
            }

            SetFocus(model, route, you);
            model.NorthDegrees = venue.PlanOf(userFloor)?.NorthDegrees ?? 0;
            return model;
        }

        /// <summary>
        /// Where a floor's name stands, in plan metres: where the route arrives on that floor, else at
        /// you, else the corner of the floor. Next to the route it stays in view when the camera frames
        /// the route, and it says which slab is which floor where it matters.
        /// </summary>
        private static (double X, double Z) LabelAnchor(VenuePackage venue, Route route, PlanPose? you, FloorPlan plan, int floor)
        {
            if (you.HasValue && you.Value.Floor == floor) return (you.Value.X, you.Value.Z);
            if (route != null)
            {
                foreach (GraphNode node in route.Nodes)
                {
                    if (node.Floor == floor) return (node.X, node.Z);
                }
            }

            PlanBounds b = plan?.View ?? NodeBounds(venue, route, floor);
            return (b.MinX, b.MinZ);
        }

        public const double FocusMarginMetres = 6.0;
        public const double MinFocusRadius = 14.0;

        private static void SetFocus(MiniatureModel model, Route route, PlanPose? you)
        {
            if (model.Parts.Count == 0) return;
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            void Take(int floor, double x, double planZ)
            {
                if (!TryElevation(model, floor, out double y)) return;
                minX = Math.Min(minX, x - FocusMarginMetres);
                maxX = Math.Max(maxX, x + FocusMarginMetres);
                minZ = Math.Min(minZ, -planZ - FocusMarginMetres);
                maxZ = Math.Max(maxZ, -planZ + FocusMarginMetres);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y + WallHeight);
            }

            if (route != null)
            {
                foreach (GraphNode node in route.Nodes) Take(node.Floor, node.X, node.Z);
            }

            if (you.HasValue) Take(you.Value.Floor, you.Value.X, you.Value.Z);

            if (minX > maxX)
            {
                model.FocusX = model.CentreX;
                model.FocusY = model.CentreY;
                model.FocusZ = model.CentreZ;
                model.FocusRadius = model.Radius;
                return;
            }

            model.FocusX = (minX + maxX) / 2;
            model.FocusY = (minY + maxY) / 2;
            model.FocusZ = (minZ + maxZ) / 2;
            double r = Math.Sqrt(((maxX - minX) * (maxX - minX)) + ((maxY - minY) * (maxY - minY)) + ((maxZ - minZ) * (maxZ - minZ))) / 2;
            model.FocusRadius = Math.Min(model.Radius, Math.Max(MinFocusRadius, r));
        }

        private static bool TryElevation(MiniatureModel model, int floor, out double y)
        {
            foreach ((int f, double e) in model.Floors)
            {
                if (f == floor)
                {
                    y = e;
                    return true;
                }
            }

            y = 0;
            return false;
        }

        private static void AddPlan(MiniatureModel model, FloorPlan plan, double y)
        {
            // The slab is the building's footprint when the plan has one (package 1.6.0), else its view.
            PlanSpace footprint = null;
            foreach (PlanSpace space in plan.Spaces)
            {
                if (space.Id == "building" && space.Outline.Count >= 3) { footprint = space; break; }
            }

            if (footprint != null) AddFootprintSlab(model, footprint.Outline, y);
            else AddSlab(model, plan.View, y);

            var spaces = new List<PlanSpace>();
            foreach (PlanSpace space in plan.Spaces)
                if (space != footprint && space.Outline.Count >= 3) spaces.Add(space);
            IReadOnlyList<int> nesting = Nesting(spaces);
            for (int s = 0; s < spaces.Count; s++)
            {
                PlanSpace space = spaces[s];
                MiniaturePart part = PartOf(space);
                MeshPart mesh = model.Part(part);
                List<int> triangles = Polygons.Triangulate(space.Outline);
                if (triangles.Count == 0) continue;
                double top = y + (part == MiniaturePart.Corridor ? CorridorLift : SpaceLift) + (nesting[s] * NestedLift);
                int start = mesh.VertexCount;
                foreach (PlanPoint p in space.Outline) mesh.Vertex(p.X, top, -p.Z);
                for (int i = 0; i < triangles.Count; i += 3) mesh.Triangle(start + triangles[i], start + triangles[i + 1], start + triangles[i + 2]);
            }

            // Walls as the 2D map draws them: flat lines, dark in the recorded zones and grey elsewhere.
            foreach (PlanSegment wall in plan.Walls)
            {
                bool demo = InDemo(plan, wall);
                FlatLine(model.Part(demo ? MiniaturePart.WallTop : MiniaturePart.WallQuiet), wall, y + (demo ? WallLift : QuietWallLift), demo ? 0.18 : 0.12);
            }

            foreach (PlanSegment glass in plan.GlassWalls) FlatLine(model.Part(MiniaturePart.WallQuiet), glass, y + QuietWallLift, 0.12);
            foreach (PlanSegment line in plan.StairLines) FlatLine(model.Part(MiniaturePart.SlabEdge), line, y + StairLineLift, 0.06);
        }

        /// <summary>
        /// How many larger spaces each space lies inside (a room inside a hall, stairs inside a corridor), up to
        /// <see cref="MaxNesting"/>: each level lies a step higher, so overlapping spaces never share a plane.
        /// </summary>
        public static IReadOnlyList<int> Nesting(IReadOnlyList<PlanSpace> spaces)
        {
            var areas = new double[spaces.Count];
            var points = new (double X, double Z)[spaces.Count];
            for (int i = 0; i < spaces.Count; i++)
            {
                areas[i] = Math.Abs(Polygons.SignedArea2(spaces[i].Outline));
                points[i] = Polygons.LabelPoint(spaces[i].Outline);
            }

            var nesting = new int[spaces.Count];
            for (int i = 0; i < spaces.Count; i++)
            {
                int depth = 0;
                for (int j = 0; j < spaces.Count && depth < MaxNesting; j++)
                {
                    if (j == i || areas[j] <= areas[i]) continue;
                    if (Polygons.Contains(spaces[j].Outline, points[i].X, points[i].Z)) depth++;
                }

                nesting[i] = depth;
            }

            return nesting;
        }

        /// <summary>A wall or line lying flat on the floor, a little longer at each end so corners close.</summary>
        private static void FlatLine(MeshPart mesh, PlanSegment line, double y, double width)
        {
            double ax = line.A.X, az = -line.A.Z, bx = line.B.X, bz = -line.B.Z;
            double len = Math.Sqrt(((bx - ax) * (bx - ax)) + ((bz - az) * (bz - az)));
            if (len < 1e-6) return;
            double ux = (bx - ax) / len * width / 2, uz = (bz - az) / len * width / 2;
            double nx = -uz, nz = ux;
            mesh.Quad(
                mesh.Vertex(ax - ux + nx, y, az - uz + nz),
                mesh.Vertex(bx + ux + nx, y, bz + uz + nz),
                mesh.Vertex(bx + ux - nx, y, bz + uz - nz),
                mesh.Vertex(ax - ux - nx, y, az - uz - nz));
        }

        /// <summary>A slab cut to the building's outline: its top in the halls' tone, its sides a shade darker.</summary>
        private static void AddFootprintSlab(MiniatureModel model, IReadOnlyList<PlanPoint> outline, double y)
        {
            MeshPart top = model.Part(MiniaturePart.Slab);
            MeshPart edge = model.Part(MiniaturePart.SlabEdge);
            List<int> triangles = Polygons.Triangulate(outline);
            int start = top.VertexCount;
            foreach (PlanPoint p in outline)
            {
                top.Vertex(p.X, y, -p.Z);
                model.Grow(p.X, y - SlabDepth, -p.Z);
                model.Grow(p.X, y + WallHeight, -p.Z);
            }

            for (int i = 0; i < triangles.Count; i += 3) top.Triangle(start + triangles[i], start + triangles[i + 1], start + triangles[i + 2]);
            for (int i = 0; i < outline.Count; i++)
            {
                PlanPoint a = outline[i], b = outline[(i + 1) % outline.Count];
                Side(edge, a.X, -a.Z, b.X, -b.Z, y - SlabDepth, y);
            }
        }

        private static MiniaturePart PartOf(PlanSpace space)
        {
            switch (space.Kind)
            {
                case PlanSpaceKind.Corridor: return MiniaturePart.Corridor;
                case PlanSpaceKind.Lift: return MiniaturePart.Lift;
                case PlanSpaceKind.Stairs: return MiniaturePart.Stairs;
                case PlanSpaceKind.Room:
                case PlanSpaceKind.Toilet:
                    return space.InDemo ? MiniaturePart.DemoSpace : MiniaturePart.Space;
                default: return MiniaturePart.Corridor;
            }
        }

        private static void AddSlab(MiniatureModel model, PlanBounds b, double y)
        {
            MeshPart top = model.Part(MiniaturePart.Slab);
            MeshPart edge = model.Part(MiniaturePart.SlabEdge);
            double x0 = b.MinX, x1 = b.MaxX, z0 = -b.MaxZ, z1 = -b.MinZ, y0 = y - SlabDepth;
            top.Quad(top.Vertex(x0, y, z0), top.Vertex(x0, y, z1), top.Vertex(x1, y, z1), top.Vertex(x1, y, z0));
            Side(edge, x0, z0, x1, z0, y0, y);
            Side(edge, x1, z0, x1, z1, y0, y);
            Side(edge, x1, z1, x0, z1, y0, y);
            Side(edge, x0, z1, x0, z0, y0, y);
            model.Grow(x0, y0, z0);
            model.Grow(x1, y + WallHeight, z1);
        }

        private static void AddUnmappedSlab(MiniatureModel model, VenuePackage venue, Route route, int floor, double y) =>
            AddSlab(model, NodeBounds(venue, route, floor), y);

        /// <summary>A floor without a plan: a slab around its graph nodes, at least 10 by 10 m.</summary>
        private static PlanBounds NodeBounds(VenuePackage venue, Route route, int floor)
        {
            PlanBounds? b = null;
            foreach (GraphNode node in venue.Graph.Nodes)
            {
                if (node.Floor != floor) continue;
                b = b.HasValue ? b.Value.Include(node.X, node.Z) : new PlanBounds(node.X, node.Z, node.X, node.Z);
            }

            PlanBounds r = (b ?? new PlanBounds(0, 0, 0, 0)).Grow(3);
            double padX = Math.Max(0, (10 - r.Width) / 2), padZ = Math.Max(0, (10 - r.Height) / 2);
            return new PlanBounds(r.MinX - padX, r.MinZ - padZ, r.MaxX + padX, r.MaxZ + padZ);
        }

        private static void Side(MeshPart mesh, double ax, double az, double bx, double bz, double y0, double y1) =>
            mesh.Quad(mesh.Vertex(ax, y0, az), mesh.Vertex(ax, y1, az), mesh.Vertex(bx, y1, bz), mesh.Vertex(bx, y0, bz));

        public const double QuietWallHeight = 0.25;

        /// <summary>Whether a wall belongs to the demo zone: its middle inside a zone, or within 1 m of one.</summary>
        private static bool InDemo(FloorPlan plan, PlanSegment wall)
        {
            if (plan.Zones.Count == 0) return true;
            double mx = (wall.A.X + wall.B.X) / 2, mz = (wall.A.Z + wall.B.Z) / 2;
            foreach (IReadOnlyList<PlanPoint> zone in plan.Zones)
            {
                if (Polygons.Contains(zone, mx, mz) || Polygons.DistanceToOutline(zone, mx, mz) < 1.0) return true;
            }

            return false;
        }

        /// <summary>
        /// The route as a flat band on each floor over a white casing, and a vertical band where it changes
        /// floor: from the last node on one shown floor to the next node on another, so a ride past a
        /// hidden floor is one straight climb.
        /// </summary>
        private static void AddRoute(MiniatureModel model, Route route, List<(int Floor, double Elevation)> floors)
        {
            MeshPart mesh = model.Part(MiniaturePart.Route);
            MeshPart casing = model.Part(MiniaturePart.RouteCasing);
            int last = -1; // the last node drawn, on a shown floor
            for (int i = 0; i < route.Nodes.Count; i++)
            {
                GraphNode b = route.Nodes[i];
                if (!TryElevation(model, b.Floor, out double yb)) continue;
                if (last >= 0)
                {
                    GraphNode a = route.Nodes[last];
                    TryElevation(model, a.Floor, out double ya);
                    if (a.Floor == b.Floor)
                    {
                        Band(casing, a.X, -a.Z, b.X, -b.Z, ya + RouteLift - 0.03, CasingWidth);
                        Band(mesh, a.X, -a.Z, b.X, -b.Z, ya + RouteLift, RouteWidth);
                    }
                    else
                    {
                        double y0 = Math.Min(ya, yb) + RouteLift, y1 = Math.Max(ya, yb) + RouteLift, h = RouteWidth / 2;
                        // two crossed vertical bands, so the climb shows from every side
                        Side(mesh, a.X - h, -a.Z, a.X + h, -a.Z, y0, y1);
                        Side(mesh, a.X, -a.Z - h, a.X, -a.Z + h, y0, y1);
                    }
                }

                last = i;
            }
        }

        private static void Band(MeshPart mesh, double ax, double az, double bx, double bz, double y, double width)
        {
            double len = Math.Sqrt(((bx - ax) * (bx - ax)) + ((bz - az) * (bz - az)));
            if (len < 1e-6) return;
            double nx = -(bz - az) / len * width / 2, nz = (bx - ax) / len * width / 2;
            // a little past each end, so the bends close
            double ex = (bx - ax) / len * width / 2, ez = (bz - az) / len * width / 2;
            mesh.Quad(
                mesh.Vertex(ax - ex + nx, y, az - ez + nz),
                mesh.Vertex(bx + ex + nx, y, bz + ez + nz),
                mesh.Vertex(bx + ex - nx, y, bz + ez - nz),
                mesh.Vertex(ax - ex - nx, y, az - ez - nz));
        }

        /// <summary>A hexagonal post standing on the floor at a plan position.</summary>
        private static void AddMarker(MeshPart mesh, MiniatureModel model, double x, double y, double planZ, double radius, double height)
        {
            double z = -planZ;
            int topCentre = mesh.Vertex(x, y + height, z);
            var ring = new int[6];
            var foot = new int[6];
            for (int k = 0; k < 6; k++)
            {
                double angle = k * Math.PI / 3;
                double px = x + (radius * Math.Cos(angle)), pz = z + (radius * Math.Sin(angle));
                ring[k] = mesh.Vertex(px, y + height, pz);
                foot[k] = mesh.Vertex(px, y + 0.05, pz);
            }

            for (int k = 0; k < 6; k++)
            {
                int n = (k + 1) % 6;
                mesh.Triangle(topCentre, ring[n], ring[k]);
                mesh.Quad(foot[k], ring[k], ring[n], foot[n]);
            }

            model.Grow(x, y + height, z);
        }
    }
}
