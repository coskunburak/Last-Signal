using System.Collections.Generic;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Shared deterministic low-poly sculpted mesh factory used at both EditTime (for persistent .asset meshes)
    /// and Runtime (zero-manual-setup fallbacks). All builders emit flat-shaded triangles with verified
    /// outward-facing normals and clean UV/bounds data.
    /// </summary>
    public static class CoopProductionMeshFactory
    {
        private static Mesh _cachedBarricadePlankMesh;
        private static Material _cachedBarricadeNailMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCaches()
        {
            _cachedBarricadePlankMesh = null;
            _cachedBarricadeNailMaterial = null;
        }

        public static Mesh GetOrCreateSharedBarricadePlankMesh()
        {
            if (_cachedBarricadePlankMesh == null)
                _cachedBarricadePlankMesh = BuildBarricadePlankMesh();
            return _cachedBarricadePlankMesh;
        }

        public static Material GetOrCreateSharedBarricadeNailMaterial()
        {
            if (_cachedBarricadeNailMaterial != null)
                return _cachedBarricadeNailMaterial;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = "M_BarricadeNailIron" };
            Color iron = new Color(0.18f, 0.19f, 0.21f, 1.0f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", iron);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", iron);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.78f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.38f);
            _cachedBarricadeNailMaterial = mat;
            return _cachedBarricadeNailMaterial;
        }

        /// <summary>
        /// Unit-normalized ([-0.5..+0.5]) 2-submesh rough-hewn timber plank with beveled edges,
        /// saw-cut/splintered ends (submesh 0 = wood), and protruding iron nail heads (submesh 1 = iron).
        /// </summary>
        public static Mesh BuildBarricadePlankMesh()
        {
            var verts = new List<Vector3>(256);
            var woodTris = new List<int>(384);
            var nailTris = new List<int>(192);

            float[] xStations = { -0.50f, -0.26f, 0.00f, 0.25f, 0.50f };
            float[] yCenterJitter = { 0.015f, -0.012f, 0.010f, -0.014f, 0.018f };
            float[] topNotch = { 0.00f, 0.00f, -0.085f, 0.02f, -0.03f };
            float[] botNotch = { 0.02f, -0.01f, 0.035f, -0.02f, 0.00f };

            const int ringSides = 8;
            var rings = new Vector3[xStations.Length, ringSides];

            // Chamfered 8-point timber cross-section in YZ plane
            Vector2[] profile =
            {
                new Vector2(-0.34f, -0.49f), // 0: bottom-back
                new Vector2( 0.34f, -0.49f), // 1: bottom-front
                new Vector2( 0.49f, -0.24f), // 2: front-lower
                new Vector2( 0.49f,  0.24f), // 3: front-upper
                new Vector2( 0.34f,  0.49f), // 4: top-front
                new Vector2(-0.34f,  0.49f), // 5: top-back
                new Vector2(-0.49f,  0.24f), // 6: back-upper
                new Vector2(-0.49f, -0.24f), // 7: back-lower
            };

            for (int r = 0; r < xStations.Length; r++)
            {
                float xBase = xStations[r];
                float yc = yCenterJitter[r];
                for (int s = 0; s < ringSides; s++)
                {
                    float z = profile[s].x;
                    float y = profile[s].y + yc;
                    if (profile[s].y > 0f) y += topNotch[r];
                    else y += botNotch[r];

                    // Subtle slanted/jagged saw-cut at outer plank ends
                    float xEndSkew = 0f;
                    if (r == 0)
                        xEndSkew = (profile[s].y > 0f ? 0.028f : -0.016f) + (z * 0.014f);
                    else if (r == xStations.Length - 1)
                        xEndSkew = (profile[s].y > 0f ? -0.026f : 0.018f) - (z * 0.014f);

                    rings[r, s] = new Vector3(xBase + xEndSkew, y, z);
                }
            }

            Vector3 plankCenter = Vector3.zero;
            for (int r = 0; r < xStations.Length - 1; r++)
            {
                Vector3 segCenter = new Vector3((xStations[r] + xStations[r + 1]) * 0.5f, 0f, 0f);
                for (int s = 0; s < ringSides; s++)
                {
                    int next = (s + 1) % ringSides;
                    AddQuadOutward(verts, woodTris, rings[r, s], rings[r, next], rings[r + 1, next], rings[r + 1, s], segCenter);
                }
            }

            // Left & right timber end-grain caps
            Vector3 leftCenter = new Vector3(-0.495f, yCenterJitter[0], 0f);
            Vector3 rightCenter = new Vector3(0.495f, yCenterJitter[xStations.Length - 1], 0f);
            int lastR = xStations.Length - 1;
            for (int s = 0; s < ringSides; s++)
            {
                int next = (s + 1) % ringSides;
                AddTriOutward(verts, woodTris, leftCenter, rings[0, s], rings[0, next], Vector3.left);
                AddTriOutward(verts, woodTris, rightCenter, rings[lastR, s], rings[lastR, next], Vector3.right);
            }
            _ = plankCenter;

            // Submesh 1: Protruding iron nail heads near both jamb attachment ends
            Vector3[] nailPos =
            {
                new Vector3(-0.420f,  0.21f,  0.50f),
                new Vector3(-0.395f, -0.21f,  0.49f),
                new Vector3( 0.420f,  0.19f,  0.50f),
                new Vector3( 0.395f, -0.22f,  0.49f),
                new Vector3(-0.420f,  0.21f, -0.49f),
                new Vector3( 0.420f, -0.21f, -0.49f),
            };
            Vector3 nailSize = new Vector3(0.022f, 0.145f, 0.15f);
            for (int i = 0; i < nailPos.Length; i++)
            {
                Vector3 tilt = new Vector3(0f, 0f, (i & 1) == 0 ? 8f : -10f);
                AddBox(verts, nailTris, nailPos[i], nailSize, tilt);
            }

            return FinalizeSubmeshMesh("M_BarricadePlank", verts, woodTris, nailTris);
        }

        public static Mesh BuildRiotHelmetMesh()
        {
            var verts = new List<Vector3>(256);
            var tris = new List<int>(384);

            // Sculpted tactical PASGT/Mich riot helmet shell: wraps back/sides/top of head, open face at +Z
            // Rings from bottom rim (y = -0.05) up to crown (y = 0.145)
            const int arcSegs = 10; // sweeps from +42 deg (right cheek) around back (-Z) to +318 deg (left cheek)
            float startAngleDeg = 42f;
            float endAngleDeg = 318f;

            float[] ringY = { -0.055f, 0.015f, 0.080f, 0.130f, 0.155f };
            float[] ringRx = { 0.125f, 0.132f, 0.124f, 0.092f, 0.042f };
            float[] ringRz = { 0.135f, 0.142f, 0.132f, 0.098f, 0.046f };

            // Outer & inner shell for solid silhouette from any angle
            Vector3[,] outer = new Vector3[ringY.Length, arcSegs + 1];
            Vector3[,] inner = new Vector3[ringY.Length, arcSegs + 1];
            Vector3 center = new Vector3(0f, 0.04f, -0.01f);

            for (int r = 0; r < ringY.Length; r++)
            {
                for (int s = 0; s <= arcSegs; s++)
                {
                    float t = s / (float)arcSegs;
                    // Angle 0 = +Z, +90 = +X, 180 = -Z, 270 = -X
                    float rad = Mathf.Lerp(startAngleDeg, endAngleDeg, t) * Mathf.Deg2Rad;
                    float x = Mathf.Sin(rad) * ringRx[r];
                    float z = Mathf.Cos(rad) * ringRz[r] - 0.01f;
                    // Slight nape drop at the back
                    float napeDrop = (r == 0 && z < 0f) ? -0.025f * Mathf.Clamp01(-z / ringRz[r]) : 0f;
                    float y = ringY[r] + napeDrop;

                    outer[r, s] = new Vector3(x, y, z);
                    inner[r, s] = new Vector3(x * 0.86f, y - (r == ringY.Length - 1 ? 0.018f : 0f), z * 0.86f);
                }
            }

            for (int r = 0; r < ringY.Length - 1; r++)
            {
                for (int s = 0; s < arcSegs; s++)
                {
                    AddQuadOutward(verts, tris, outer[r, s], outer[r, s + 1], outer[r + 1, s + 1], outer[r + 1, s], center);
                    AddQuadInward(verts, tris, inner[r, s], inner[r, s + 1], inner[r + 1, s + 1], inner[r + 1, s], center);
                }
            }

            // Crown cap
            Vector3 crownOuter = new Vector3(0f, 0.162f, -0.01f);
            Vector3 crownInner = new Vector3(0f, 0.142f, -0.01f);
            int topR = ringY.Length - 1;
            for (int s = 0; s < arcSegs; s++)
            {
                AddTriOutward(verts, tris, crownOuter, outer[topR, s], outer[topR, s + 1], Vector3.up);
                AddTriOutward(verts, tris, crownInner, inner[topR, s + 1], inner[topR, s], Vector3.down);
            }

            // Front brow visor lip bridging across the forehead (+Z)
            AddBox(verts, tris, new Vector3(0f, 0.088f, 0.095f), new Vector3(0.205f, 0.036f, 0.085f), new Vector3(-16f, 0f, 0f));
            // Angled ballistic polycarbonate face shield (tucked close to brow)
            AddBox(verts, tris, new Vector3(0f, 0.025f, 0.132f), new Vector3(0.190f, 0.085f, 0.018f), new Vector3(8f, 0f, 0f));
            // Side helmet rail mounts
            AddBox(verts, tris, new Vector3(-0.128f, 0.035f, 0.015f), new Vector3(0.020f, 0.035f, 0.095f), Vector3.zero);
            AddBox(verts, tris, new Vector3(0.128f, 0.035f, 0.015f), new Vector3(0.020f, 0.035f, 0.095f), Vector3.zero);

            return FinalizeMesh("M_ZombieRiotHelmet", verts, tris);
        }

        public static Mesh BuildRiotVestMesh()
        {
            var verts = new List<Vector3>(256);
            var tris = new List<int>(384);

            // Contoured tactical SAPI plate-carrier vest centered around chest origin
            // Front shooter-cut ballistic plate
            AddTaperedPlate(verts, tris, center: new Vector3(0f, 0.02f, 0.125f), widthBottom: 0.28f, widthTop: 0.21f, height: 0.34f, depth: 0.048f, tiltDegX: -4f);
            // Back SAPI plate
            AddTaperedPlate(verts, tris, center: new Vector3(0f, 0.02f, -0.120f), widthBottom: 0.28f, widthTop: 0.22f, height: 0.34f, depth: 0.045f, tiltDegX: 3f);
            // Left & right armored cummerbund ribs
            AddBox(verts, tris, new Vector3(-0.155f, -0.045f, 0f), new Vector3(0.042f, 0.165f, 0.21f), Vector3.zero);
            AddBox(verts, tris, new Vector3(0.155f, -0.045f, 0f), new Vector3(0.042f, 0.165f, 0.21f), Vector3.zero);
            // Padded shoulder straps bridging front and back plates
            AddBox(verts, tris, new Vector3(-0.095f, 0.195f, 0f), new Vector3(0.068f, 0.035f, 0.22f), Vector3.zero);
            AddBox(verts, tris, new Vector3(0.095f, 0.195f, 0f), new Vector3(0.068f, 0.035f, 0.22f), Vector3.zero);
            // Front magazine/utility pouches on lower chest
            AddBox(verts, tris, new Vector3(-0.072f, -0.065f, 0.158f), new Vector3(0.065f, 0.105f, 0.038f), Vector3.zero);
            AddBox(verts, tris, new Vector3(0.0f, -0.065f, 0.158f), new Vector3(0.065f, 0.105f, 0.038f), Vector3.zero);
            AddBox(verts, tris, new Vector3(0.072f, -0.065f, 0.158f), new Vector3(0.065f, 0.105f, 0.038f), Vector3.zero);
            // Raised tactical collar guard
            AddBox(verts, tris, new Vector3(0f, 0.185f, -0.095f), new Vector3(0.175f, 0.055f, 0.040f), new Vector3(-15f, 0f, 0f));

            return FinalizeMesh("M_ZombieRiotVest", verts, tris);
        }

        public static Mesh BuildHowlerThroatSacMesh()
        {
            var verts = new List<Vector3>(128);
            var tris = new List<int>(192);

            // Organic ribbed bio-luminescent throat gland tucked cleanly on anterior neck
            AddFacetedBlob(verts, tris, Vector3.zero, new Vector3(0.075f, 0.068f, 0.078f), rings: 4, sides: 8, seed: 0x4107u);
            AddFacetedBlob(verts, tris, new Vector3(-0.038f, -0.015f, 0.015f), new Vector3(0.045f, 0.042f, 0.048f), rings: 3, sides: 6, seed: 0x7713u);
            AddFacetedBlob(verts, tris, new Vector3(0.038f, -0.015f, 0.015f), new Vector3(0.045f, 0.042f, 0.048f), rings: 3, sides: 6, seed: 0x8921u);

            return FinalizeMesh("M_HowlerThroatSac", verts, tris);
        }

        public static Mesh BuildSignalHuskNoduleMesh()
        {
            var verts = new List<Vector3>(160);
            var tris = new List<int>(240);

            // Asymmetric crystalline dorsal bio-signal cluster mounted on upper back
            AddFacetedBlob(verts, tris, new Vector3(0f, 0.0f, 0f), new Vector3(0.115f, 0.125f, 0.105f), rings: 4, sides: 7, seed: 0xA419u);
            AddFacetedBlob(verts, tris, new Vector3(-0.075f, 0.045f, -0.025f), new Vector3(0.068f, 0.078f, 0.068f), rings: 3, sides: 6, seed: 0xB523u);
            AddFacetedBlob(verts, tris, new Vector3(0.072f, -0.035f, -0.020f), new Vector3(0.062f, 0.070f, 0.062f), rings: 3, sides: 6, seed: 0xC637u);

            return FinalizeMesh("M_SignalHuskNodule", verts, tris);
        }

        public static Mesh BuildSapiArmorPlatePickupMesh()
        {
            var verts = new List<Vector3>(192);
            var bodyTris = new List<int>(192);
            var trimTris = new List<int>(96);

            // Submesh 0: Shooter-cut beveled SAPI ceramic armor plate (~0.28m x 0.34m x 0.045m)
            AddTaperedPlate(verts, bodyTris, center: Vector3.zero, widthBottom: 0.27f, widthTop: 0.17f, height: 0.33f, depth: 0.042f, tiltDegX: 0f);
            // Rear foam trauma pad backing
            AddTaperedPlate(verts, bodyTris, center: new Vector3(0f, -0.01f, -0.024f), widthBottom: 0.24f, widthTop: 0.15f, height: 0.29f, depth: 0.016f, tiltDegX: 0f);
            // Molded grip ribs across top and bottom
            AddBox(verts, bodyTris, new Vector3(0f, 0.085f, 0.023f), new Vector3(0.16f, 0.024f, 0.012f), Vector3.zero);
            AddBox(verts, bodyTris, new Vector3(0f, -0.095f, 0.023f), new Vector3(0.21f, 0.024f, 0.012f), Vector3.zero);

            // Submesh 1: Sleek cyan ballistic chevron & edge indicator strips
            AddBox(verts, trimTris, new Vector3(0f, 0.015f, 0.025f), new Vector3(0.12f, 0.022f, 0.010f), new Vector3(0f, 0f, 22f));
            AddBox(verts, trimTris, new Vector3(0f, -0.020f, 0.025f), new Vector3(0.14f, 0.018f, 0.010f), Vector3.zero);

            return FinalizeSubmeshMesh("M_Pickup_SapiArmorPlate", verts, bodyTris, trimTris);
        }

        public static Mesh BuildPowerUpCoreMesh()
        {
            var verts = new List<Vector3>(128);
            var tris = new List<int>(192);

            // Crisp faceted octahedral/diamond energy core (~0.28m diameter)
            float rMid = 0.145f;
            float rY = 0.185f;
            const int sides = 8;
            Vector3 top = new Vector3(0f, rY, 0f);
            Vector3 bot = new Vector3(0f, -rY, 0f);
            Vector3[] upperRing = new Vector3[sides];
            Vector3[] lowerRing = new Vector3[sides];

            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                float aOff = a + (Mathf.PI / sides);
                upperRing[s] = new Vector3(Mathf.Cos(a) * rMid, 0.045f, Mathf.Sin(a) * rMid);
                lowerRing[s] = new Vector3(Mathf.Cos(aOff) * rMid, -0.045f, Mathf.Sin(aOff) * rMid);
            }

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddTriOutward(verts, tris, top, upperRing[s], upperRing[next], (top + upperRing[s] + upperRing[next]) / 3f);
                AddTriOutward(verts, tris, bot, lowerRing[next], lowerRing[s], (bot + lowerRing[s] + lowerRing[next]) / 3f);
                AddTriOutward(verts, tris, upperRing[s], lowerRing[s], upperRing[next], (upperRing[s] + lowerRing[s] + upperRing[next]) / 3f);
                AddTriOutward(verts, tris, upperRing[next], lowerRing[s], lowerRing[next], (upperRing[next] + lowerRing[s] + lowerRing[next]) / 3f);
            }

            return FinalizeMesh("M_PowerUp_Core", verts, tris);
        }

        public static Mesh BuildPowerUpRingMesh()
        {
            var verts = new List<Vector3>(192);
            var tris = new List<int>(256);

            // Thin chamfered octagonal orbital containment ring (replaces raw cube)
            const int sides = 10;
            float rOuter = 0.275f;
            float rInner = 0.225f;
            float halfH = 0.022f;

            Vector3[] oTop = new Vector3[sides];
            Vector3[] oBot = new Vector3[sides];
            Vector3[] iTop = new Vector3[sides];
            Vector3[] iBot = new Vector3[sides];

            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float sn = Mathf.Sin(a);
                oTop[s] = new Vector3(c * rOuter, halfH, sn * rOuter);
                oBot[s] = new Vector3(c * rOuter, -halfH, sn * rOuter);
                iTop[s] = new Vector3(c * rInner, halfH, sn * rInner);
                iBot[s] = new Vector3(c * rInner, -halfH, sn * rInner);
            }

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                Vector3 radialOut = new Vector3(oTop[s].x + oTop[next].x, 0f, oTop[s].z + oTop[next].z);
                AddQuadOutward(verts, tris, oBot[s], oBot[next], oTop[next], oTop[s], Vector3.zero);
                AddQuadInward(verts, tris, iBot[s], iBot[next], iTop[next], iTop[s], Vector3.zero);
                AddQuadWithNormal(verts, tris, oTop[s], oTop[next], iTop[next], iTop[s], Vector3.up);
                AddQuadWithNormal(verts, tris, oBot[s], oBot[next], iBot[next], iBot[s], Vector3.down);
                _ = radialOut;
            }

            return FinalizeMesh("M_PowerUp_Ring", verts, tris);
        }

        public static Mesh BuildPowerUpBeamMesh()
        {
            var verts = new List<Vector3>(96);
            var tris = new List<int>(128);

            // Slender tapered vertical energy column: Y in [-1, 1] so scale.y=0.90 yields exact 1.8m beam height
            const int sides = 10;
            float rBot = 1.0f;
            float rTop = 0.25f;
            Vector3[] bot = new Vector3[sides];
            Vector3[] top = new Vector3[sides];

            for (int s = 0; s < sides; s++)
            {
                float a = (s / (float)sides) * Mathf.PI * 2f;
                bot[s] = new Vector3(Mathf.Cos(a) * rBot, -1.0f, Mathf.Sin(a) * rBot);
                top[s] = new Vector3(Mathf.Cos(a) * rTop, 1.0f, Mathf.Sin(a) * rTop);
            }

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddQuadOutward(verts, tris, bot[s], bot[next], top[next], top[s], Vector3.zero);
            }

            return FinalizeMesh("M_PowerUp_Beam", verts, tris);
        }

        public static Mesh BuildSeveredHeadFragmentMesh()
        {
            var verts = new List<Vector3>(128);
            var extTris = new List<int>(128);
            var fleshTris = new List<int>(96);

            // Compact fractured cranial/jaw shard (~0.14m, curved skull cap outside + wet crimson inner fracture)
            const int arcSegs = 6;
            float rOuter = 0.085f;
            float rInner = 0.062f;
            Vector3[] oBot = new Vector3[arcSegs + 1];
            Vector3[] oTop = new Vector3[arcSegs + 1];
            Vector3[] iBot = new Vector3[arcSegs + 1];
            Vector3[] iTop = new Vector3[arcSegs + 1];

            for (int s = 0; s <= arcSegs; s++)
            {
                float a = Mathf.Lerp(-75f, 85f, s / (float)arcSegs) * Mathf.Deg2Rad;
                float c = Mathf.Cos(a);
                float sn = Mathf.Sin(a);
                oBot[s] = new Vector3(sn * rOuter, -0.055f + (s % 2) * 0.015f, c * rOuter);
                oTop[s] = new Vector3(sn * rOuter * 0.72f, 0.062f - (s % 2) * 0.012f, c * rOuter * 0.72f);
                iBot[s] = new Vector3(sn * rInner, -0.048f + (s % 2) * 0.015f, c * rInner);
                iTop[s] = new Vector3(sn * rInner * 0.68f, 0.052f - (s % 2) * 0.012f, c * rInner * 0.68f);
            }

            for (int s = 0; s < arcSegs; s++)
            {
                AddQuadOutward(verts, extTris, oBot[s], oBot[s + 1], oTop[s + 1], oTop[s], Vector3.zero);
                AddQuadInward(verts, fleshTris, iBot[s], iBot[s + 1], iTop[s + 1], iTop[s], Vector3.zero);
                AddQuadWithNormal(verts, fleshTris, oTop[s], oTop[s + 1], iTop[s + 1], iTop[s], Vector3.up);
                AddQuadWithNormal(verts, fleshTris, oBot[s], oBot[s + 1], iBot[s + 1], iBot[s], Vector3.down);
            }

            AddQuadWithNormal(verts, fleshTris, oBot[0], oTop[0], iTop[0], iBot[0], Vector3.left);
            AddQuadWithNormal(verts, fleshTris, oBot[arcSegs], oTop[arcSegs], iTop[arcSegs], iBot[arcSegs], Vector3.right);

            return FinalizeSubmeshMesh("CoopSeveredHeadChunkMesh", verts, extTris, fleshTris);
        }

        public static Mesh BuildSeveredArmLimbMesh()
        {
            return BuildTaperedSeveredLimbMesh(
                "CoopSeveredArmChunkMesh",
                sides: 7,
                yLevels: new[] { -0.18f, -0.04f, 0.11f, 0.18f },
                radiiX: new[] { 0.036f, 0.048f, 0.055f, 0.042f },
                radiiZ: new[] { 0.034f, 0.046f, 0.054f, 0.040f },
                bendZ: 0.022f,
                handFlange: true);
        }

        public static Mesh BuildSeveredLegLimbMesh()
        {
            return BuildTaperedSeveredLimbMesh(
                "CoopSeveredLegChunkMesh",
                sides: 7,
                yLevels: new[] { -0.22f, -0.05f, 0.12f, 0.22f },
                radiiX: new[] { 0.048f, 0.064f, 0.074f, 0.058f },
                radiiZ: new[] { 0.055f, 0.070f, 0.080f, 0.062f },
                bendZ: -0.028f,
                handFlange: false);
        }

        private static Mesh BuildTaperedSeveredLimbMesh(
            string meshName,
            int sides,
            float[] yLevels,
            float[] radiiX,
            float[] radiiZ,
            float bendZ,
            bool handFlange)
        {
            var verts = new List<Vector3>(192);
            var extTris = new List<int>(192);
            var fleshTris = new List<int>(96);

            int rings = yLevels.Length;
            var ringVerts = new Vector3[rings, sides];
            for (int r = 0; r < rings; r++)
            {
                float bz = (r == 1 || r == 2) ? bendZ : 0f;
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s / (float)sides) * Mathf.PI * 2f;
                    float jagged = (r == rings - 1 && (s & 1) == 0) ? 0.024f : 0f;
                    ringVerts[r, s] = new Vector3(
                        Mathf.Cos(angle) * radiiX[r],
                        yLevels[r] + jagged,
                        Mathf.Sin(angle) * radiiZ[r] + bz);
                }
            }

            // Exterior limb shaft (submesh 0)
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    Vector3 center = new Vector3(0f, (yLevels[r] + yLevels[r + 1]) * 0.5f, 0f);
                    AddQuadOutward(verts, extTris, ringVerts[r, s], ringVerts[r, next], ringVerts[r + 1, next], ringVerts[r + 1, s], center);
                }
            }

            // Distal hand/boot end cap (submesh 0)
            Vector3 bottomCenter = new Vector3(0f, yLevels[0] - (handFlange ? 0.025f : 0.018f), handFlange ? 0.018f : 0.032f);
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddTriOutward(verts, extTris, bottomCenter, ringVerts[0, s], ringVerts[0, next], Vector3.down);
            }

            // Proximal severed wet-flesh & protruding bone stump end (submesh 1)
            Vector3 topFleshCenter = new Vector3(0f, yLevels[rings - 1] + 0.005f, 0f);
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddTriOutward(verts, fleshTris, topFleshCenter, ringVerts[rings - 1, s], ringVerts[rings - 1, next], Vector3.up);
            }

            // Jagged bone nub protruding from severed end (submesh 1)
            AddBox(verts, fleshTris, new Vector3(0f, yLevels[rings - 1] + 0.025f, 0f), new Vector3(0.028f, 0.055f, 0.028f), new Vector3(8f, 15f, -6f));

            return FinalizeSubmeshMesh(meshName, verts, extTris, fleshTris);
        }

        private static void AddTaperedPlate(
            List<Vector3> verts,
            List<int> tris,
            Vector3 center,
            float widthBottom,
            float widthTop,
            float height,
            float depth,
            float tiltDegX)
        {
            float halfH = height * 0.5f;
            float halfD = depth * 0.5f;
            float hb = widthBottom * 0.5f;
            float hm = Mathf.Lerp(hb, widthTop * 0.5f, 0.35f);
            float ht = widthTop * 0.5f;
            Quaternion rot = Quaternion.Euler(tiltDegX, 0f, 0f);

            // Shooter-cut hexagonal plate profile: bottom corners, mid shoulder corners, top corners
            Vector3[] front =
            {
                new Vector3(-hb, -halfH, halfD),
                new Vector3( hb, -halfH, halfD),
                new Vector3( hb, halfH * 0.25f, halfD),
                new Vector3( ht, halfH, halfD * 0.85f),
                new Vector3(-ht, halfH, halfD * 0.85f),
                new Vector3(-hb, halfH * 0.25f, halfD),
            };
            Vector3[] back =
            {
                new Vector3(-hb, -halfH, -halfD),
                new Vector3( hb, -halfH, -halfD),
                new Vector3( hb, halfH * 0.25f, -halfD),
                new Vector3( ht, halfH, -halfD * 0.85f),
                new Vector3(-ht, halfH, -halfD * 0.85f),
                new Vector3(-hb, halfH * 0.25f, -halfD),
            };
            _ = hm;

            for (int i = 0; i < 6; i++)
            {
                front[i] = center + rot * front[i];
                back[i] = center + rot * back[i];
            }

            Vector3 fCenter = center + rot * new Vector3(0f, 0f, halfD);
            Vector3 bCenter = center + rot * new Vector3(0f, 0f, -halfD);
            Vector3 fNorm = rot * Vector3.forward;
            Vector3 bNorm = rot * Vector3.back;

            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                AddTriOutward(verts, tris, fCenter, front[i], front[next], fNorm);
                AddTriOutward(verts, tris, bCenter, back[i], back[next], bNorm);
                AddQuadOutward(verts, tris, back[i], back[next], front[next], front[i], center);
            }
        }

        private static void AddBox(List<Vector3> verts, List<int> tris, Vector3 center, Vector3 size, Vector3 eulerDeg)
        {
            Vector3 h = size * 0.5f;
            Quaternion q = Quaternion.Euler(eulerDeg);

            Vector3[] c =
            {
                center + q * new Vector3(-h.x, -h.y, -h.z),
                center + q * new Vector3( h.x, -h.y, -h.z),
                center + q * new Vector3( h.x,  h.y, -h.z),
                center + q * new Vector3(-h.x,  h.y, -h.z),
                center + q * new Vector3(-h.x, -h.y,  h.z),
                center + q * new Vector3( h.x, -h.y,  h.z),
                center + q * new Vector3( h.x,  h.y,  h.z),
                center + q * new Vector3(-h.x,  h.y,  h.z),
            };

            AddQuadWithNormal(verts, tris, c[0], c[3], c[2], c[1], q * Vector3.back);
            AddQuadWithNormal(verts, tris, c[4], c[5], c[6], c[7], q * Vector3.forward);
            AddQuadWithNormal(verts, tris, c[0], c[4], c[7], c[3], q * Vector3.left);
            AddQuadWithNormal(verts, tris, c[1], c[2], c[6], c[5], q * Vector3.right);
            AddQuadWithNormal(verts, tris, c[3], c[7], c[6], c[2], q * Vector3.up);
            AddQuadWithNormal(verts, tris, c[0], c[1], c[5], c[4], q * Vector3.down);
        }

        private static void AddFacetedBlob(List<Vector3> verts, List<int> tris, Vector3 center, Vector3 radii, int rings, int sides, uint seed)
        {
            var ringPts = new Vector3[rings - 1, sides];
            for (int r = 1; r < rings; r++)
            {
                float phi = (r / (float)rings) * Mathf.PI;
                float sinP = Mathf.Sin(phi);
                float cosP = Mathf.Cos(phi);
                for (int s = 0; s < sides; s++)
                {
                    float theta = (s / (float)sides) * Mathf.PI * 2f;
                    float jitter = 0.85f + 0.30f * HashUnit(seed, r * 19 + s);
                    ringPts[r - 1, s] = center + new Vector3(
                        Mathf.Cos(theta) * sinP * radii.x * jitter,
                        cosP * radii.y * jitter,
                        Mathf.Sin(theta) * sinP * radii.z * jitter);
                }
            }

            Vector3 top = center + new Vector3(0f, radii.y, 0f);
            Vector3 bot = center + new Vector3(0f, -radii.y, 0f);

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddTriOutward(verts, tris, top, ringPts[0, s], ringPts[0, next], (top - center));
                AddTriOutward(verts, tris, bot, ringPts[rings - 2, s], ringPts[rings - 2, next], (bot - center));
            }

            for (int r = 0; r < rings - 2; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    AddQuadOutward(verts, tris, ringPts[r + 1, s], ringPts[r + 1, next], ringPts[r, next], ringPts[r, s], center);
                }
            }
        }

        private static void AddQuadOutward(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 interiorCenter)
        {
            Vector3 mid = (a + b + c + d) * 0.25f;
            AddQuadWithNormal(verts, tris, a, b, c, d, mid - interiorCenter);
        }

        private static void AddQuadInward(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 interiorCenter)
        {
            Vector3 mid = (a + b + c + d) * 0.25f;
            AddQuadWithNormal(verts, tris, a, b, c, d, interiorCenter - mid);
        }

        private static void AddQuadWithNormal(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 desiredNormal)
        {
            AddTriOutward(verts, tris, a, b, c, desiredNormal);
            AddTriOutward(verts, tris, a, c, d, desiredNormal);
        }

        private static void AddTriOutward(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 desiredNormal)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredNormal) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
            }

            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static Mesh FinalizeMesh(string name, List<Vector3> verts, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh FinalizeSubmeshMesh(string name, List<Vector3> verts, List<int> submesh0, List<int> submesh1)
        {
            var mesh = new Mesh { name = name };
            mesh.subMeshCount = 2;
            mesh.SetVertices(verts);
            mesh.SetTriangles(submesh0, 0);
            mesh.SetTriangles(submesh1, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float HashUnit(uint seed, int index)
        {
            uint h = seed ^ ((uint)(index + 1) * 0x9E3779B9u);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535.0f;
        }
    }
}
