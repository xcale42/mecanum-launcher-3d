using System.Collections.Generic;
using UnityEngine;

namespace LauncherSim
{
    /// <summary>
    /// Pure procedural 3D engineering mesh generators for LEGO Technic parts,
    /// toothed spur gears, helical worm gears, coiled steel tension springs,
    /// corrugated PP plastic sheets, crinkled masking tape, spoked crank wheels,
    /// and hollow target cups.
    /// </summary>
    public static class ProceduralMeshFactory
    {
        /// <summary>
        /// Builds a toothed LEGO-style spur gear centered on the Z axis (thickness along Z).
        /// </summary>
        public static Mesh CreateSpurGearMesh(
            string name,
            int teeth,
            float outerRadius,
            float rootRadius,
            float thickness,
            float boreRadius = 0.028f,
            int weightHoles = 8,
            float holeRingRadius = 0f,
            float holeRadius = 0.024f)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float halfT = thickness * 0.5f;
            int samplesPerTooth = 4;
            int total = teeth * samplesPerTooth;

            // Build outer profile points in XY plane
            var profile = new Vector2[total];
            for (int t = 0; t < teeth; t++)
            {
                float baseAng = (t / (float)teeth) * Mathf.PI * 2f;
                float step = (1f / teeth) * Mathf.PI * 2f;
                // 4 points per tooth: root start, tip start, tip end, root end
                float a0 = baseAng + step * 0.08f;
                float a1 = baseAng + step * 0.25f;
                float a2 = baseAng + step * 0.52f;
                float a3 = baseAng + step * 0.70f;

                profile[t * 4 + 0] = new Vector2(Mathf.Cos(a0) * rootRadius, Mathf.Sin(a0) * rootRadius);
                profile[t * 4 + 1] = new Vector2(Mathf.Cos(a1) * outerRadius, Mathf.Sin(a1) * outerRadius);
                profile[t * 4 + 2] = new Vector2(Mathf.Cos(a2) * outerRadius, Mathf.Sin(a2) * outerRadius);
                profile[t * 4 + 3] = new Vector2(Mathf.Cos(a3) * rootRadius, Mathf.Sin(a3) * rootRadius);
            }

            // Inner bore circle sampled with same count for clean radial quads
            var bore = new Vector2[total];
            for (int i = 0; i < total; i++)
            {
                float ang = (i / (float)total) * Mathf.PI * 2f;
                bore[i] = new Vector2(Mathf.Cos(ang) * boreRadius, Mathf.Sin(ang) * boreRadius);
            }

            // Front face (+Z) & Back face (-Z) as annular strips
            for (int i = 0; i < total; i++)
            {
                int next = (i + 1) % total;
                Vector2 o0 = profile[i];
                Vector2 o1 = profile[next];
                Vector2 b0 = bore[i];
                Vector2 b1 = bore[next];

                // Front (+Z)
                AddQuad(verts, tris, uvs,
                    new Vector3(b0.x, b0.y, halfT),
                    new Vector3(o0.x, o0.y, halfT),
                    new Vector3(o1.x, o1.y, halfT),
                    new Vector3(b1.x, b1.y, halfT),
                    outerRadius);

                // Back (-Z)
                AddQuad(verts, tris, uvs,
                    new Vector3(b1.x, b1.y, -halfT),
                    new Vector3(o1.x, o1.y, -halfT),
                    new Vector3(o0.x, o0.y, -halfT),
                    new Vector3(b0.x, b0.y, -halfT),
                    outerRadius);

                // Outer tooth flank
                AddQuad(verts, tris, uvs,
                    new Vector3(o0.x, o0.y, -halfT),
                    new Vector3(o1.x, o1.y, -halfT),
                    new Vector3(o1.x, o1.y, halfT),
                    new Vector3(o0.x, o0.y, halfT),
                    outerRadius);

                // Inner bore wall
                AddQuad(verts, tris, uvs,
                    new Vector3(b1.x, b1.y, -halfT),
                    new Vector3(b0.x, b0.y, -halfT),
                    new Vector3(b0.x, b0.y, halfT),
                    new Vector3(b1.x, b1.y, halfT),
                    outerRadius);
            }

            // Raised LEGO Technic hub collar around center
            float hubR = Mathf.Max(boreRadius * 1.9f, rootRadius * 0.24f);
            AddCylinderRing(verts, tris, uvs, boreRadius, hubR, thickness * 1.28f, 20);

            // Technic weight-reduction boss rings on face (gives iconic LEGO 40T look)
            if (weightHoles > 0 && holeRingRadius > boreRadius + holeRadius * 1.3f && holeRingRadius < rootRadius - holeRadius * 1.3f)
            {
                for (int h = 0; h < weightHoles; h++)
                {
                    float ang = (h / (float)weightHoles) * Mathf.PI * 2f;
                    Vector3 center = new Vector3(Mathf.Cos(ang) * holeRingRadius, Mathf.Sin(ang) * holeRingRadius, 0f);
                    AddCylinderRing(verts, tris, uvs, holeRadius * 0.72f, holeRadius * 1.18f, thickness * 1.14f, 12, center);
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a real helical LEGO Technic worm gear along the X axis.
        /// </summary>
        public static Mesh CreateWormGearMesh(string name, float coreRadius, float threadRadius, float length, float turns)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            // Central core cylinder along X
            AddCylinderAlongX(verts, tris, uvs, coreRadius, length, 20);

            // Helical thread ribbon swept around core along X
            int steps = Mathf.Max(48, Mathf.RoundToInt(turns * 28));
            int crossSegs = 6;
            float tubeR = (threadRadius - coreRadius) * 0.62f;
            float helixR = coreRadius + (threadRadius - coreRadius) * 0.42f;
            float usableLen = length * 0.88f;

            var ringCenters = new Vector3[steps + 1];
            var ringRight = new Vector3[steps + 1];
            var ringUp = new Vector3[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float x = (u - 0.5f) * usableLen;
                float ang = u * turns * Mathf.PI * 2f;
                Vector3 radial = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
                Vector3 tangent = new Vector3(usableLen / (turns * Mathf.PI * 2f), -Mathf.Sin(ang) * helixR, Mathf.Cos(ang) * helixR).normalized;
                ringCenters[i] = new Vector3(x, radial.y * helixR, radial.z * helixR);
                ringRight[i] = radial;
                ringUp[i] = Vector3.Cross(tangent, radial).normalized;
            }

            int baseVert = verts.Count;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                // Taper thread ends cleanly
                float taper = Mathf.SmoothStep(0f, 1f, Mathf.Min(u * 10f, (1f - u) * 10f));
                float r = tubeR * (0.25f + 0.75f * taper);
                for (int j = 0; j < crossSegs; j++)
                {
                    float a = (j / (float)crossSegs) * Mathf.PI * 2f;
                    // Slightly trapezoidal screw profile
                    Vector3 offset = ringRight[i] * (Mathf.Cos(a) * r * 1.15f) + ringUp[i] * (Mathf.Sin(a) * r * 0.72f);
                    verts.Add(ringCenters[i] + offset);
                    uvs.Add(new Vector2(u * turns, j / (float)crossSegs));
                }
            }

            for (int i = 0; i < steps; i++)
            {
                for (int j = 0; j < crossSegs; j++)
                {
                    int jNext = (j + 1) % crossSegs;
                    int a = baseVert + i * crossSegs + j;
                    int b = baseVert + i * crossSegs + jNext;
                    int c = baseVert + (i + 1) * crossSegs + jNext;
                    int d = baseVert + (i + 1) * crossSegs + j;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a LEGO Technic spoked pulley / steering crank wheel (Z axis).
        /// </summary>
        public static Mesh CreateSpokedWheelMesh(string name, float outerRadius, float rimThickness, float hubRadius, int spokes, float depth)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            AddCylinderRing(verts, tris, uvs, outerRadius - rimThickness, outerRadius, depth, 32);
            AddCylinderRing(verts, tris, uvs, hubRadius * 0.35f, hubRadius, depth * 1.45f, 18);

            float spokeLen = (outerRadius - rimThickness * 0.6f) - hubRadius * 0.7f;
            float spokeMid = hubRadius * 0.7f + spokeLen * 0.5f;
            for (int s = 0; s < spokes; s++)
            {
                float ang = (s / (float)spokes) * Mathf.PI * 2f;
                Quaternion rot = Quaternion.Euler(0f, 0f, ang * Mathf.Rad2Deg);
                Vector3 pos = rot * new Vector3(spokeMid, 0f, 0f);
                AddBox(verts, tris, uvs, pos, new Vector3(spokeLen, rimThickness * 0.82f, depth * 0.72f), rot);
            }

            // Off-center crank pin boss on one spoke (for connecting rod!)
            float pinR = outerRadius * 0.68f;
            AddCylinderRing(verts, tris, uvs, 0.008f, rimThickness * 0.72f, depth * 2.1f, 12, new Vector3(pinR, 0f, depth * 0.45f));

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a LEGO Technic beam along X with side pin-hole collars and optional top studs.
        /// </summary>
        public static Mesh CreateTechnicBeamMesh(string name, int holes, float pitch, float height, float width, bool withTopStuds)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float totalLen = holes * pitch;
            // Main body box
            AddBox(verts, tris, uvs, Vector3.zero, new Vector3(totalLen, height, width), Quaternion.identity);

            // Side pin-hole recessed-looking collars along both +Z and -Z faces
            float holeOuterR = Mathf.Min(height, pitch) * 0.36f;
            float holeInnerR = holeOuterR * 0.66f;
            for (int i = 0; i < holes; i++)
            {
                float x = (i - (holes - 1) * 0.5f) * pitch;
                AddCylinderRing(verts, tris, uvs, holeInnerR, holeOuterR, width + 0.009f, 12, new Vector3(x, 0f, 0f));

                if (withTopStuds)
                {
                    float studR = pitch * 0.30f;
                    float studH = pitch * 0.22f;
                    AddCylinderAlongY(verts, tris, uvs, studR, studH, 12, new Vector3(x, height * 0.5f + studH * 0.5f, 0f));
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a sleek CNC-machined robotics linkage bar along X with rounded circular pivot bosses at both ends (zero LEGO studs).
        /// When verticalBosses is true, boss cylinders align with Y (XZ-plane linkages); otherwise with Z (XY-plane linkages).
        /// </summary>
        public static Mesh CreateMachinedLinkMesh(string name, float pinSpan, float height, float thickness, bool verticalBosses = false)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float halfSpan = Mathf.Max(0.01f, pinSpan * 0.5f);
            float bossR = verticalBosses ? (thickness * 0.54f) : (height * 0.54f);
            float bodyH = verticalBosses ? (height * 0.92f) : (height * 0.84f);
            float bodyW = verticalBosses ? (thickness * 0.84f) : (thickness * 0.92f);

            // Clean slim center bar between the two end bosses
            AddBox(verts, tris, uvs, Vector3.zero, new Vector3(pinSpan, bodyH, bodyW), Quaternion.identity);

            // Smooth cylindrical pivot bosses at both ends (-halfSpan and +halfSpan)
            if (verticalBosses)
            {
                AddCylinderAlongY(verts, tris, uvs, bossR, height, 18, new Vector3(-halfSpan, 0f, 0f));
                AddCylinderAlongY(verts, tris, uvs, bossR, height, 18, new Vector3(+halfSpan, 0f, 0f));
            }
            else
            {
                AddCylinderRing(verts, tris, uvs, bossR * 0.36f, bossR, thickness, 18, new Vector3(-halfSpan, 0f, 0f));
                AddCylinderRing(verts, tris, uvs, bossR * 0.36f, bossR, thickness, 18, new Vector3(+halfSpan, 0f, 0f));
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a clean, subtly beveled CNC plate / satin panel (zero studs, zero corrugated noise).
        /// </summary>
        public static Mesh CreateCleanPanelMesh(string name, float width, float height, float thickness)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float inset = Mathf.Min(width, height) * 0.025f;
            inset = Mathf.Clamp(inset, 0.004f, 0.014f);
            // Main plate core
            AddBox(verts, tris, uvs, Vector3.zero, new Vector3(width, height, thickness * 0.78f), Quaternion.identity);
            // Subtle stepped satin face bevel for crisp studio highlights
            AddBox(verts, tris, uvs, Vector3.zero, new Vector3(width - inset * 2f, height - inset * 2f, thickness), Quaternion.identity);

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a watertight horizontal plate (XZ plane, thickness along Y) with a clean circular seating hole cut through it.
        /// </summary>
        public static Mesh CreatePlateWithHoleMesh(
            string name,
            float sizeX,
            float sizeZ,
            float thickness,
            float holeRadius,
            Vector2 holeOffsetXZ = default,
            int circleSegments = 32)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float hx = sizeX * 0.5f;
            float hz = sizeZ * 0.5f;
            float ht = thickness * 0.5f;
            float cx = Mathf.Clamp(holeOffsetXZ.x, -hx + holeRadius + 0.01f, hx - holeRadius - 0.01f);
            float cz = Mathf.Clamp(holeOffsetXZ.y, -hz + holeRadius + 0.01f, hz - holeRadius - 0.01f);

            // Combine uniform circle angles with exact 4 corner angles so the outer rectangle stays razor-sharp
            var angles = new List<float>(circleSegments + 4);
            for (int i = 0; i < circleSegments; i++)
                angles.Add((i / (float)circleSegments) * Mathf.PI * 2f);

            Vector2[] corners =
            {
                new Vector2( hx - cx,  hz - cz),
                new Vector2(-hx - cx,  hz - cz),
                new Vector2(-hx - cx, -hz - cz),
                new Vector2( hx - cx, -hz - cz)
            };
            foreach (var c in corners)
            {
                float a = Mathf.Atan2(c.y, c.x);
                if (a < 0f) a += Mathf.PI * 2f;
                bool dup = false;
                for (int k = 0; k < angles.Count; k++)
                    if (Mathf.Abs(angles[k] - a) < 0.015f) { dup = true; break; }
                if (!dup) angles.Add(a);
            }
            angles.Sort();

            int n = angles.Count;
            var inner = new Vector2[n];
            var outer = new Vector2[n];

            for (int i = 0; i < n; i++)
            {
                float dx = Mathf.Cos(angles[i]);
                float dz = Mathf.Sin(angles[i]);
                inner[i] = new Vector2(cx + dx * holeRadius, cz + dz * holeRadius);

                float tx = Mathf.Abs(dx) > 1e-5f ? ((dx > 0f ? (hx - cx) : (-hx - cx)) / dx) : 1e6f;
                float tz = Mathf.Abs(dz) > 1e-5f ? ((dz > 0f ? (hz - cz) : (-hz - cz)) / dz) : 1e6f;
                float t = Mathf.Min(tx, tz);
                outer[i] = new Vector2(cx + dx * t, cz + dz * t);
            }

            float uvScale = Mathf.Max(sizeX, sizeZ);
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Vector2 i0 = inner[i], i1 = inner[next];
                Vector2 o0 = outer[i], o1 = outer[next];

                // Top face (+Y normal): i0 -> i1 -> o1 -> o0 (CCW in XZ looking from +Y -> check cross: (i1-i0)x(o1-i0) = +Y!)
                AddQuad(verts, tris, uvs,
                    new Vector3(i0.x, ht, i0.y),
                    new Vector3(i1.x, ht, i1.y),
                    new Vector3(o1.x, ht, o1.y),
                    new Vector3(o0.x, ht, o0.y),
                    uvScale);

                // Bottom face (-Y normal)
                AddQuad(verts, tris, uvs,
                    new Vector3(o0.x, -ht, o0.y),
                    new Vector3(o1.x, -ht, o1.y),
                    new Vector3(i1.x, -ht, i1.y),
                    new Vector3(i0.x, -ht, i0.y),
                    uvScale);

                // Outer edge wall (outward normal)
                AddQuad(verts, tris, uvs,
                    new Vector3(o0.x, -ht, o0.y),
                    new Vector3(o0.x,  ht, o0.y),
                    new Vector3(o1.x,  ht, o1.y),
                    new Vector3(o1.x, -ht, o1.y),
                    uvScale);

                // Inner circular socket wall (pointing inward toward hole center)
                AddQuad(verts, tris, uvs,
                    new Vector3(i1.x, -ht, i1.y),
                    new Vector3(i1.x,  ht, i1.y),
                    new Vector3(i0.x,  ht, i0.y),
                    new Vector3(i0.x, -ht, i0.y),
                    uvScale);
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a classic studded LEGO baseplate (XZ plane, bottom at Y = 0).
        /// </summary>
        public static Mesh CreateBaseplateMesh(string name, int studsX, int studsZ, float pitch, float plateThickness)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float sizeX = studsX * pitch;
            float sizeZ = studsZ * pitch;
            AddBox(verts, tris, uvs, new Vector3(0f, plateThickness * 0.5f, 0f), new Vector3(sizeX, plateThickness, sizeZ), Quaternion.identity);

            float studR = pitch * 0.30f;
            float studH = pitch * 0.22f;
            for (int ix = 0; ix < studsX; ix++)
            {
                for (int iz = 0; iz < studsZ; iz++)
                {
                    float x = (ix - (studsX - 1) * 0.5f) * pitch;
                    float z = (iz - (studsZ - 1) * 0.5f) * pitch;
                    AddCylinderAlongY(verts, tris, uvs, studR, studH, 10, new Vector3(x, plateThickness + studH * 0.5f, z));
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a ribbed corrugated PP plastic sheet (width along X, height along Y, thickness along Z, vertical flutes).
        /// </summary>
        public static Mesh CreateCorrugatedSheetMesh(string name, float width, float height, float thickness, int fluteCount)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            // Core sheet
            AddBox(verts, tris, uvs, Vector3.zero, new Vector3(width, height, thickness * 0.76f), Quaternion.identity);

            // Subtle corrugated vertical ribs on both faces
            int ribs = Mathf.Clamp(fluteCount, 4, 42);
            float ribPitch = width / ribs;
            float ribW = ribPitch * 0.44f;
            for (int i = 0; i < ribs; i++)
            {
                float x = -width * 0.5f + (i + 0.5f) * ribPitch;
                AddBox(verts, tris, uvs, new Vector3(x, 0f, 0f), new Vector3(ribW, height, thickness), Quaternion.identity);
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a slightly organic crinkled masking tape strip (length along X, width along Y, thin along Z).
        /// </summary>
        public static Mesh CreateMaskingTapeMesh(string name, float length, float width, float thickness, int seed)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            int segsX = 8;
            int segsY = 2;
            float halfT = thickness * 0.5f;

            var gridF = new Vector3[(segsX + 1) * (segsY + 1)];
            var gridB = new Vector3[(segsX + 1) * (segsY + 1)];

            for (int ix = 0; ix <= segsX; ix++)
            {
                float ux = ix / (float)segsX;
                float x = (ux - 0.5f) * length;
                for (int iy = 0; iy <= segsY; iy++)
                {
                    float uy = iy / (float)segsY;
                    float y = (uy - 0.5f) * width;
                    // Subtle hand-torn edges & tiny surface ripple that never dips into underlying board
                    float crinkle = Mathf.Sin((ux * 8.5f + seed * 1.7f) + uy * 2.7f) * thickness * 0.18f;
                    float edgeJitter = (ix == 0 || ix == segsX) ? Mathf.Sin(uy * 11f + seed * 3.3f) * width * 0.035f : 0f;
                    int idx = ix * (segsY + 1) + iy;
                    gridF[idx] = new Vector3(x + edgeJitter, y, halfT + crinkle);
                    gridB[idx] = new Vector3(x + edgeJitter, y, -halfT + crinkle);
                }
            }

            for (int ix = 0; ix < segsX; ix++)
            {
                for (int iy = 0; iy < segsY; iy++)
                {
                    int i00 = ix * (segsY + 1) + iy;
                    int i10 = (ix + 1) * (segsY + 1) + iy;
                    int i11 = (ix + 1) * (segsY + 1) + (iy + 1);
                    int i01 = ix * (segsY + 1) + (iy + 1);

                    // Front (+Z)
                    AddQuad(verts, tris, uvs, gridF[i00], gridF[i01], gridF[i11], gridF[i10], length);
                    // Back (-Z)
                    AddQuad(verts, tris, uvs, gridB[i10], gridB[i11], gridB[i01], gridB[i00], length);
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a hollow tapered target cup (bottom at Y = 0, open top at Y = height).
        /// </summary>
        public static Mesh CreateTargetCupMesh(string name, float bottomRadius, float topRadius, float height, float wallThickness, int segments = 24)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float inBotR = Mathf.Max(0.02f, bottomRadius - wallThickness);
            float inTopR = Mathf.Max(0.02f, topRadius - wallThickness);
            float floorY = wallThickness * 1.2f;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 ob0 = new Vector3(c0 * bottomRadius, 0f, s0 * bottomRadius);
                Vector3 ob1 = new Vector3(c1 * bottomRadius, 0f, s1 * bottomRadius);
                Vector3 ot0 = new Vector3(c0 * topRadius, height, s0 * topRadius);
                Vector3 ot1 = new Vector3(c1 * topRadius, height, s1 * topRadius);

                Vector3 ib0 = new Vector3(c0 * inBotR, floorY, s0 * inBotR);
                Vector3 ib1 = new Vector3(c1 * inBotR, floorY, s1 * inBotR);
                Vector3 it0 = new Vector3(c0 * inTopR, height, s0 * inTopR);
                Vector3 it1 = new Vector3(c1 * inTopR, height, s1 * inTopR);

                // Outer wall
                AddQuad(verts, tris, uvs, ob0, ot0, ot1, ob1, height);
                // Inner wall
                AddQuad(verts, tris, uvs, ib1, it1, it0, ib0, height);
                // Top rim
                AddQuad(verts, tris, uvs, ot0, it0, it1, ot1, topRadius);

                // Inner floor & outer bottom triangles
                AddTri(verts, tris, uvs, new Vector3(0f, floorY, 0f), ib1, ib0, bottomRadius);
                AddTri(verts, tris, uvs, new Vector3(0f, 0f, 0f), ob0, ob1, bottomRadius);
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds the hub + dual flanges of a Mecanum wheel (rotation axis = X, diameter = 2*radius).
        /// </summary>
        public static Mesh CreateMecanumHubMesh(string name, float hubRadius, float width)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            // Central cylindrical drum along X
            AddCylinderAlongX(verts, tris, uvs, hubRadius * 0.72f, width * 0.96f, 24);
            // Left & right octagonal/round side mounting plates along X
            float plateX = width * 0.38f;
            float plateT = width * 0.14f;
            AddBox(verts, tris, uvs, new Vector3(-plateX, 0f, 0f), new Vector3(plateT, hubRadius * 1.55f, hubRadius * 1.55f), Quaternion.Euler(22.5f, 0f, 0f));
            AddBox(verts, tris, uvs, new Vector3(-plateX, 0f, 0f), new Vector3(plateT, hubRadius * 1.55f, hubRadius * 1.55f), Quaternion.Euler(67.5f, 0f, 0f));
            AddBox(verts, tris, uvs, new Vector3( plateX, 0f, 0f), new Vector3(plateT, hubRadius * 1.55f, hubRadius * 1.55f), Quaternion.Euler(22.5f, 0f, 0f));
            AddBox(verts, tris, uvs, new Vector3( plateX, 0f, 0f), new Vector3(plateT, hubRadius * 1.55f, hubRadius * 1.55f), Quaternion.Euler(67.5f, 0f, 0f));

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds the 9 angled 45-degree rubber rollers around a Mecanum wheel (rotation axis = X).
        /// rollerSign = +1 or -1 sets left-handed vs right-handed 45-degree X-pattern!
        /// </summary>
        public static Mesh CreateMecanumRollersMesh(string name, float ringRadius, float rollerRadius, float rollerLength, int rollerCount, float rollerSign)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            const int segs = 10;
            for (int r = 0; r < rollerCount; r++)
            {
                float theta = (r / (float)rollerCount) * Mathf.PI * 2f;
                // Center of roller around wheel circumference in YZ plane
                Vector3 center = new Vector3(0f, Mathf.Cos(theta) * ringRadius, Mathf.Sin(theta) * ringRadius);
                Vector3 radial = new Vector3(0f, Mathf.Cos(theta), Mathf.Sin(theta));
                Vector3 tangent = new Vector3(0f, -Mathf.Sin(theta), Mathf.Cos(theta));
                // Roller axis is angled 45 degrees between wheel axle (+X) and wheel tangent
                Vector3 axis = (Vector3.right + tangent * rollerSign).normalized;
                Vector3 binormal = Vector3.Cross(axis, radial).normalized;

                // Tapered barrel roller (3 rings: end0, mid, end1)
                float halfL = rollerLength * 0.5f;
                Vector3 p0 = center - axis * halfL;
                Vector3 pM = center;
                Vector3 p1 = center + axis * halfL;
                float rEnd = rollerRadius * 0.72f;
                float rMid = rollerRadius;

                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    Vector3 d0 = radial * Mathf.Cos(a0) + binormal * Mathf.Sin(a0);
                    Vector3 d1 = radial * Mathf.Cos(a1) + binormal * Mathf.Sin(a1);

                    // First half barrel
                    AddQuad(verts, tris, uvs, p0 + d0 * rEnd, p0 + d1 * rEnd, pM + d1 * rMid, pM + d0 * rMid, rollerLength);
                    // Second half barrel
                    AddQuad(verts, tris, uvs, pM + d0 * rMid, pM + d1 * rMid, p1 + d1 * rEnd, p1 + d0 * rEnd, rollerLength);
                    // Caps
                    AddTri(verts, tris, uvs, p0, p0 + d1 * rEnd, p0 + d0 * rEnd, rollerRadius);
                    AddTri(verts, tris, uvs, p1, p1 + d0 * rEnd, p1 + d1 * rEnd, rollerRadius);
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a realistic twisted silver iron binding wire loop (固定鐵絲) tying the lower TT motor to the frame.
        /// </summary>
        public static Mesh CreateBindingWireMesh(string name, Vector3[] points, float wireRadius = 0.008f, int tubeSegs = 6)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            if (points == null || points.Length < 2)
                return BuildMesh(name, verts, tris, uvs);

            int baseVert = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 tangent = i == 0
                    ? (points[1] - points[0]).normalized
                    : (i == points.Length - 1 ? (points[i] - points[i - 1]).normalized : (points[i + 1] - points[i - 1]).normalized);
                Vector3 upRef = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 right = Vector3.Cross(tangent, upRef).normalized;
                Vector3 up = Vector3.Cross(right, tangent).normalized;

                for (int j = 0; j < tubeSegs; j++)
                {
                    float a = (j / (float)tubeSegs) * Mathf.PI * 2f;
                    verts.Add(points[i] + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * wireRadius);
                    uvs.Add(new Vector2(i / (float)points.Length, j / (float)tubeSegs));
                }
            }

            for (int i = 0; i < points.Length - 1; i++)
            {
                for (int j = 0; j < tubeSegs; j++)
                {
                    int jn = (j + 1) % tubeSegs;
                    int a = baseVert + i * tubeSegs + j;
                    int b = baseVert + i * tubeSegs + jn;
                    int c = baseVert + (i + 1) * tubeSegs + jn;
                    int d = baseVert + (i + 1) * tubeSegs + j;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                }
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Builds a sleek flat hollow bullseye ring lying in the XZ plane (centered at Y = 0).
        /// </summary>
        public static Mesh CreateHollowRingMesh(string name, float innerRadius, float outerRadius, float height, int segments = 40)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var uvs = new List<Vector2>();

            float hy = height * 0.5f;
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 to0 = new Vector3(c0 * outerRadius, hy, s0 * outerRadius);
                Vector3 to1 = new Vector3(c1 * outerRadius, hy, s1 * outerRadius);
                Vector3 ti0 = new Vector3(c0 * innerRadius, hy, s0 * innerRadius);
                Vector3 ti1 = new Vector3(c1 * innerRadius, hy, s1 * innerRadius);

                Vector3 bo0 = new Vector3(c0 * outerRadius, -hy, s0 * outerRadius);
                Vector3 bo1 = new Vector3(c1 * outerRadius, -hy, s1 * outerRadius);
                Vector3 bi0 = new Vector3(c0 * innerRadius, -hy, s0 * innerRadius);
                Vector3 bi1 = new Vector3(c1 * innerRadius, -hy, s1 * innerRadius);

                // Top face (+Y upward normal in Unity left-handed coords)
                AddQuad(verts, tris, uvs, ti0, ti1, to1, to0, outerRadius);
                // Bottom face (-Y downward normal)
                AddQuad(verts, tris, uvs, bi0, bo0, bo1, bi1, outerRadius);
                // Outer edge (outward normal)
                AddQuad(verts, tris, uvs, bo0, to0, to1, bo1, outerRadius);
                // Inner edge (inward normal)
                AddQuad(verts, tris, uvs, bi1, ti1, ti0, bi0, outerRadius);
            }

            return BuildMesh(name, verts, tris, uvs);
        }

        /// <summary>
        /// Updates (in-place, zero GC allocs once sized) a coiled helical steel extension spring mesh
        /// stretching from local origin (0,0,0) to (0,0,length) along +Z.
        /// </summary>
        public static void UpdateCoilSpringMesh(
            Mesh mesh,
            float length,
            int coils,
            float coilRadius,
            float wireRadius,
            int stepsPerCoil = 12,
            int tubeSegs = 6)
        {
            length = Mathf.Max(0.08f, length);
            int totalSteps = coils * stepsPerCoil;
            int ringCount = totalSteps + 1;
            int vertCount = ringCount * tubeSegs;

            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[totalSteps * tubeSegs * 6];

            float leadLen = Mathf.Min(0.045f, length * 0.14f);
            float bodyLen = Mathf.Max(0.02f, length - leadLen * 2f);

            for (int i = 0; i < ringCount; i++)
            {
                float u = i / (float)totalSteps;
                float z;
                float r;
                float ang = u * coils * Mathf.PI * 2f;

                if (u < 0.08f)
                {
                    float t = u / 0.08f;
                    z = Mathf.Lerp(0f, leadLen, t);
                    r = Mathf.Lerp(0f, coilRadius, t);
                }
                else if (u > 0.92f)
                {
                    float t = (u - 0.92f) / 0.08f;
                    z = Mathf.Lerp(length - leadLen, length, t);
                    r = Mathf.Lerp(coilRadius, 0f, t);
                }
                else
                {
                    float t = (u - 0.08f) / 0.84f;
                    z = leadLen + t * bodyLen;
                    r = coilRadius;
                }

                Vector3 center = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, z);
                Vector3 radial = r > 0.0001f ? new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) : Vector3.right;
                Vector3 tangent = new Vector3(-Mathf.Sin(ang) * r * coils * Mathf.PI * 2f, Mathf.Cos(ang) * r * coils * Mathf.PI * 2f, bodyLen).normalized;
                Vector3 binormal = Vector3.Cross(tangent, radial).normalized;

                for (int j = 0; j < tubeSegs; j++)
                {
                    float a = (j / (float)tubeSegs) * Mathf.PI * 2f;
                    Vector3 offset = (radial * Mathf.Cos(a) + binormal * Mathf.Sin(a)) * wireRadius;
                    int idx = i * tubeSegs + j;
                    verts[idx] = center + offset;
                    uvs[idx] = new Vector2(u * coils, j / (float)tubeSegs);
                }
            }

            int ti = 0;
            for (int i = 0; i < totalSteps; i++)
            {
                for (int j = 0; j < tubeSegs; j++)
                {
                    int jn = (j + 1) % tubeSegs;
                    int a = i * tubeSegs + j;
                    int b = i * tubeSegs + jn;
                    int c = (i + 1) * tubeSegs + jn;
                    int d = (i + 1) * tubeSegs + j;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = a; tris[ti++] = d; tris[ti++] = c;
                }
            }

            mesh.Clear();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        // -------------------- Geometry Helpers --------------------

        private static void AddTri(List<Vector3> verts, List<int> tris, List<Vector2> uvs, Vector3 a, Vector3 b, Vector3 c, float uvScale)
        {
            int idx = verts.Count;
            float inv = uvScale > 0.0001f ? 1f / uvScale : 1f;
            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(new Vector2(a.x * inv, a.y * inv));
            uvs.Add(new Vector2(b.x * inv, b.y * inv));
            uvs.Add(new Vector2(c.x * inv, c.y * inv));
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        private static void AddQuad(List<Vector3> verts, List<int> tris, List<Vector2> uvs, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale)
        {
            int idx = verts.Count;
            float inv = uvScale > 0.0001f ? 1f / uvScale : 1f;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(0f, Vector3.Distance(a, b) * inv));
            uvs.Add(new Vector2(Vector3.Distance(b, c) * inv, Vector3.Distance(a, b) * inv));
            uvs.Add(new Vector2(Vector3.Distance(a, d) * inv, 0f));
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
        }

        private static void AddBox(List<Vector3> verts, List<int> tris, List<Vector2> uvs, Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3 h = size * 0.5f;
            Vector3[] c =
            {
                center + rot * new Vector3(-h.x, -h.y, -h.z),
                center + rot * new Vector3( h.x, -h.y, -h.z),
                center + rot * new Vector3( h.x,  h.y, -h.z),
                center + rot * new Vector3(-h.x,  h.y, -h.z),
                center + rot * new Vector3(-h.x, -h.y,  h.z),
                center + rot * new Vector3( h.x, -h.y,  h.z),
                center + rot * new Vector3( h.x,  h.y,  h.z),
                center + rot * new Vector3(-h.x,  h.y,  h.z)
            };

            float s = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            AddQuad(verts, tris, uvs, c[0], c[3], c[2], c[1], s); // -Z
            AddQuad(verts, tris, uvs, c[5], c[6], c[7], c[4], s); // +Z
            AddQuad(verts, tris, uvs, c[4], c[7], c[3], c[0], s); // -X
            AddQuad(verts, tris, uvs, c[1], c[2], c[6], c[5], s); // +X
            AddQuad(verts, tris, uvs, c[3], c[7], c[6], c[2], s); // +Y
            AddQuad(verts, tris, uvs, c[4], c[0], c[1], c[5], s); // -Y
        }

        private static void AddCylinderRing(
            List<Vector3> verts,
            List<int> tris,
            List<Vector2> uvs,
            float innerR,
            float outerR,
            float depth,
            int segs,
            Vector3 center = default)
        {
            float hz = depth * 0.5f;
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 fO0 = center + new Vector3(c0 * outerR, s0 * outerR, hz);
                Vector3 fO1 = center + new Vector3(c1 * outerR, s1 * outerR, hz);
                Vector3 fI0 = center + new Vector3(c0 * innerR, s0 * innerR, hz);
                Vector3 fI1 = center + new Vector3(c1 * innerR, s1 * innerR, hz);

                Vector3 bO0 = center + new Vector3(c0 * outerR, s0 * outerR, -hz);
                Vector3 bO1 = center + new Vector3(c1 * outerR, s1 * outerR, -hz);
                Vector3 bI0 = center + new Vector3(c0 * innerR, s0 * innerR, -hz);
                Vector3 bI1 = center + new Vector3(c1 * innerR, s1 * innerR, -hz);

                AddQuad(verts, tris, uvs, fI0, fO0, fO1, fI1, outerR);
                AddQuad(verts, tris, uvs, bI1, bO1, bO0, bI0, outerR);
                AddQuad(verts, tris, uvs, bO0, bO1, fO1, fO0, outerR);
                AddQuad(verts, tris, uvs, bI1, bI0, fI0, fI1, outerR);
            }
        }

        private static void AddCylinderAlongY(List<Vector3> verts, List<int> tris, List<Vector2> uvs, float radius, float height, int segs, Vector3 center)
        {
            float hy = height * 0.5f;
            Vector3 topC = center + new Vector3(0f, hy, 0f);
            Vector3 botC = center + new Vector3(0f, -hy, 0f);
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                Vector3 t0 = center + new Vector3(Mathf.Cos(a0) * radius, hy, Mathf.Sin(a0) * radius);
                Vector3 t1 = center + new Vector3(Mathf.Cos(a1) * radius, hy, Mathf.Sin(a1) * radius);
                Vector3 b0 = center + new Vector3(Mathf.Cos(a0) * radius, -hy, Mathf.Sin(a0) * radius);
                Vector3 b1 = center + new Vector3(Mathf.Cos(a1) * radius, -hy, Mathf.Sin(a1) * radius);

                AddQuad(verts, tris, uvs, b0, t0, t1, b1, radius);
                AddTri(verts, tris, uvs, topC, t1, t0, radius);
                AddTri(verts, tris, uvs, botC, b0, b1, radius);
            }
        }

        private static void AddCylinderAlongX(List<Vector3> verts, List<int> tris, List<Vector2> uvs, float radius, float length, int segs)
        {
            float hx = length * 0.5f;
            Vector3 rightC = new Vector3(hx, 0f, 0f);
            Vector3 leftC = new Vector3(-hx, 0f, 0f);
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                Vector3 r0 = new Vector3(hx, Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius);
                Vector3 r1 = new Vector3(hx, Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius);
                Vector3 l0 = new Vector3(-hx, Mathf.Cos(a0) * radius, Mathf.Sin(a0) * radius);
                Vector3 l1 = new Vector3(-hx, Mathf.Cos(a1) * radius, Mathf.Sin(a1) * radius);

                AddQuad(verts, tris, uvs, l0, l1, r1, r0, radius);
                AddTri(verts, tris, uvs, rightC, r0, r1, radius);
                AddTri(verts, tris, uvs, leftC, l1, l0, radius);
            }
        }

        private static Mesh BuildMesh(string name, List<Vector3> verts, List<int> tris, List<Vector2> uvs)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, uvs);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
