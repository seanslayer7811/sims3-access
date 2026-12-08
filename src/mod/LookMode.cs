// Look mode (Ctrl+Shift+Space), live mode only: a pointer in the world that
// the arrow keys move, saying what is under it - a counter, a Sim, wood floor,
// grass, the street - and that [ and ] left- and right-click, as the mouse
// would there.
//
// The camera glides (CameraController.RequestLerpToTarget, which keeps its
// angle) so the pointer is always the middle of the screen, and the real mouse
// cursor is put there too (UIManager.SetCursorPosition). Then the game's own
// pick says what is under it (SceneMgrWindow.GetPickArgs - exactly what a
// mouse click would act on), and a click is the scene window's own mouse
// down and up events, so the game answers with its pie menu, Go Here and so
// on, just as for a real click.
using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;
using Sims3.UI;

namespace Sims3Access
{
    public static class LookMode
    {
        public static bool Active;
        private static Vector3 sPoint;
        private const float kStep = 1f;          // metres per arrow press
        private const float kBigStep = 4f;       // with Shift

        public static void Toggle()
        {
            if (Active) { Stop(); return; }
            Sim sim = Who.Active();
            if (sim == null) { Bootstrap.Say("Look mode works while playing a Sim."); return; }
            try { sPoint = sim.Position; } catch { Bootstrap.Say("Could not find your Sim."); return; }
            sLastLot = ulong.MaxValue;
            Active = true;
            Bootstrap.Log("look mode on");
            Bootstrap.Say("Look mode on. Arrows move the pointer, Up goes away from the camera; Shift with an arrow goes further. " +
                          "Enter there opens a Sim's or object's actions, or on the ground sends your Sim there. " +
                          "Shift+Enter centres the camera. Space reads again, Home goes back to your Sim, " +
                          "Escape or Ctrl+Shift+Space turns it off.");
            // Read where the pointer starts, but leave the camera where the
            // player had it: it moves only once the pointer does.
            Look(false);
        }

        public static void Stop()
        {
            if (!Active) return;
            Active = false;
            Bootstrap.Log("look mode off");
            Bootstrap.Say("Look mode off.");
        }

        /// <summary>A key while look mode is on. True if it was one of its own.</summary>
        public static bool Key(int key, bool shift)
        {
            switch (key)
            {
                case 38: Move(0, shift); return true;      // Up: away from the camera
                case 40: Move(2, shift); return true;      // Down: towards it
                case 39: Move(1, shift); return true;      // Right
                case 37: Move(3, shift); return true;      // Left
                case 32: Look(false); return true;              // Space: read again
                case 36:                                   // Home: back to your Sim
                    {
                        Sim sim = Who.Active();
                        if (sim != null) { try { sPoint = sim.Position; } catch { } }
                        Bootstrap.Say("Back at your Sim.");
                        Look(true);
                        return true;
                    }
                // Enter clicks: the game never passed [ and ] on to the mod in
                // any log, so they cannot be the only way. Kept, in case.
                case 13: Click(shift); return true;        // Enter left click, Shift+Enter right click
                case 219: Click(false); return true;       // [ left click
                case 221: Click(true); return true;        // ] right click
                case 27:                                   // Escape
                case 8: Stop(); return true;               // Backspace
            }
            return false;
        }

        /// <summary>One step on the ground, relative to the camera, as a mouse moves on the screen.</summary>
        private static void Move(int direction, bool far)
        {
            Vector3 f = Vector3.UnitZ;
            try
            {
                Vector3 d = CameraController.GetTarget() - CameraController.GetPosition();
                float len = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
                if (len > 0.001f) f = new Vector3(d.x / len, 0f, d.z / len);
            }
            catch
            {
            }
            Vector3 right = new Vector3(f.z, 0f, -f.x);
            float n = far ? kBigStep : kStep;
            switch (direction)
            {
                case 0: sPoint = new Vector3(sPoint.x + f.x * n, sPoint.y, sPoint.z + f.z * n); break;
                case 2: sPoint = new Vector3(sPoint.x - f.x * n, sPoint.y, sPoint.z - f.z * n); break;
                case 1: sPoint = new Vector3(sPoint.x + right.x * n, sPoint.y, sPoint.z + right.z * n); break;
                case 3: sPoint = new Vector3(sPoint.x - right.x * n, sPoint.y, sPoint.z - right.z * n); break;
            }
            Look(true);
        }

        private static float CentreX() { try { return UIManager.GetMainWindow().Area.Width / 2f; } catch { return 640f; } }
        private static float CentreY() { try { return UIManager.GetMainWindow().Area.Height / 2f; } catch { return 360f; } }

        /// <summary>Centre the camera and the mouse on the pointer, then say what is under it.</summary>
        // Each look is numbered; a newer move makes an older one's late
        // steps stand down, so holding an arrow reads only where it stops.
        private static int sLookNumber;

        /// <summary>
        /// Centre the camera and the mouse on the pointer, then say what is
        /// under it. Timed by the reader's frame tick (Later), never by
        /// Simulator.Sleep: that counts game time, which stands still while
        /// the game is paused, and the first look then never finished.
        /// </summary>
        private static void Look(bool moveCamera)
        {
            int number = ++sLookNumber;
            if (moveCamera)
            {
                try { CameraController.RequestLerpToTarget(sPoint, 0.15f, false); }
                catch (Exception ex) { Bootstrap.Log("look camera failed: " + ex.Message); }
            }
            // Without a camera move there is nothing to wait for.
            Later.After(moveCamera ? 220 : 0, delegate
            {
                if (number != sLookNumber || !Active) return;
                if (moveCamera) { try { UIManager.SetCursorPosition(new Vector2(CentreX(), CentreY())); } catch { } }
                Later.After(moveCamera ? 60 : 0, delegate
                {
                    if (number != sLookNumber || !Active) return;
                    try
                    {
                        // What is at the pointer, from the world itself: the
                        // mouse pick at the screen's middle read "Sea" for every
                        // spot on a houseboat. The pick is only the fallback.
                        string said = WorldWords(sPoint);
                        ScenePickObjectType type = ScenePickObjectType.None;
                        if (said == null)
                        {
                            SceneMgrWindow scene = UIManager.GetSceneWindow();
                            if (scene != null)
                            {
                                ScenePickArgs pick = scene.GetPickArgs();
                                type = pick.mObjectType;
                                said = Describe(pick);
                            }
                        }
                        if (said == null) said = "Nothing here. Move back towards your Sim, or press Home";
                        string lot = LotWords(sPoint);
                        if (lot != null) said = lot + ". " + said;
                        Bootstrap.Log("look: " + (type == ScenePickObjectType.None ? "world" : type.ToString()) + " -> " + said);
                        Bootstrap.Say(said);
                    }
                    catch (Exception ex)
                    {
                        Bootstrap.Log("look failed: " + ex.Message);
                        Bootstrap.Say("Could not tell what is there.");
                    }
                });
            });
        }

        private static ulong sLastLot = ulong.MaxValue;
        private static GameObject sAtPointer;     // the object or Sim the last look found, if any

        /// <summary>"On 12 Sim Lane" when the pointer moves onto another lot, "Off the lot" when it leaves one.</summary>
        private static string LotWords(Vector3 at)
        {
            ulong id = 0;
            try { LotLocation l = LotLocation.Invalid; id = World.GetLotLocation(at, ref l); } catch { return null; }
            if (id == sLastLot) return null;
            bool first = sLastLot == ulong.MaxValue;
            sLastLot = id;
            if (first) return null;
            if (id == 0) return "Off the lot";
            try
            {
                Sims3.Gameplay.Core.Lot lot = Sims3.Gameplay.Core.LotManager.GetLot(id);
                if (lot == null) return null;
                string name = Words.Clean(lot.Name);
                if (string.IsNullOrEmpty(name)) name = Words.Clean(lot.Address);
                return string.IsNullOrEmpty(name) ? "Onto a lot" : "Onto " + name;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// The thing within reach of the pointer (the nearest named object or
        /// Sim on this level), else the floor or ground there. Null if the
        /// world has nothing to say.
        /// </summary>
        private static string WorldWords(Vector3 at)
        {
            GameObject best = null;
            float bestD = 0.8f;
            try
            {
                GameObject[] near = Sims3.Gameplay.Queries.GetObjects<GameObject>(at, 1.5f);
                if (near != null)
                {
                    foreach (GameObject o in near)
                    {
                        if (o == null) continue;
                        Vector3 p;
                        try { if (!o.InWorld) continue; p = o.Position; } catch { continue; }
                        if (Math.Abs(p.y - at.y) > 2.2f) continue;          // another floor
                        float dx = p.x - at.x, dz = p.z - at.z;
                        float d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d >= bestD) continue;
                        string n = null;
                        try { n = Words.Clean(o is Sim ? ((Sim)o).Name : o.GetLocalizedName()); } catch { }
                        if (string.IsNullOrEmpty(n) || n.StartsWith("*")) continue;
                        if (n.IndexOf("Jig", StringComparison.Ordinal) >= 0 && n.IndexOf(' ') < 0) continue;
                        best = o;
                        bestD = d;
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("look objects failed: " + ex.Message);
            }
            sAtPointer = best;
            if (best != null)
            {
                string n = Words.Clean(best is Sim ? ((Sim)best).Name : best.GetLocalizedName());
                if (ReferenceEquals(best, Who.Active())) return "You, " + n;
                return best is Sim ? "Sim " + n : n + ScanScreen.StateWords(best);
            }
            try
            {
                switch (World.GetTerrainType(at))
                {
                    case TerrainType.LotFloor:
                        {
                            string s = Surface(at, true);
                            return s == "plain" ? "Floor" : Capital(s) + " floor";
                        }
                    case TerrainType.LotTerrain:
                    case TerrainType.WorldTerrain: return Capital(Surface(at, false));
                    case TerrainType.WorldSea: return "Sea";
                    case TerrainType.WorldRoad: return "Street";
                    case TerrainType.WorldPond:
                    case TerrainType.LotPond: return "Pond";
                    case TerrainType.LotPool: return "Pool";
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("look ground failed: " + ex.Message);
            }
            return null;
        }

        /// <summary>What the game's pick found, in words.</summary>
        private static string Describe(ScenePickArgs pick)
        {
            switch (pick.mObjectType)
            {
                case ScenePickObjectType.Object:
                case ScenePickObjectType.Sim:
                    {
                        GameObject o = null;
                        try { o = GameObject.GetObject(new ObjectGuid(pick.mObjectId)); } catch { }
                        if (o != null)
                        {
                            string name = null;
                            try { name = Words.Clean(o is Sim ? ((Sim)o).Name : o.GetLocalizedName()); } catch { }
                            if (!string.IsNullOrEmpty(name) && !name.StartsWith("*"))
                                return (o is Sim ? "Sim " : "") + name + (o is Sim ? "" : ScanScreen.StateWords(o));
                        }
                        return "Something here, with no name";
                    }
                case ScenePickObjectType.Floor: return Capital(Surface(pick.mWorldPos, true)) + " floor";
                case ScenePickObjectType.Terrain: return Capital(Surface(pick.mWorldPos, false));
                case ScenePickObjectType.Wall: return "Wall";
                case ScenePickObjectType.PoolWall: return "Pool edge";
                case ScenePickObjectType.RoadStreet: return "Street";
                case ScenePickObjectType.RoadSidewalk: return "Sidewalk";
                case ScenePickObjectType.WaterPond: return "Pond";
                case ScenePickObjectType.WaterSea: return "Sea";
                case ScenePickObjectType.WaterPool: return "Pool";
                case ScenePickObjectType.Fence: return "Fence";
                case ScenePickObjectType.ModularStairs: return "Stairs";
            }
            return "Nothing here. Move back towards your Sim, or press Home";
        }

        /// <summary>
        /// The game names floors by their footstep-sound codes ("Cpet" read as
        /// "Cpet floor"); these are the words for them.
        /// </summary>
        private static string FloorCode(string code)
        {
            string c = code.ToLower();
            if (c.StartsWith("cpet") || c.StartsWith("carp") || c.StartsWith("rug")) return "carpet";
            if (c.StartsWith("wood") || c.StartsWith("deck")) return "wood";
            if (c.StartsWith("tile")) return "tile";
            if (c.StartsWith("lino") || c.StartsWith("vinyl")) return "linoleum";
            if (c.StartsWith("ston") || c.StartsWith("rock") || c.StartsWith("brick")) return "stone";
            if (c.StartsWith("marb")) return "marble";
            if (c.StartsWith("metl") || c.StartsWith("meta")) return "metal";
            if (c.StartsWith("conc") || c.StartsWith("ceme")) return "concrete";
            if (c.StartsWith("glas")) return "glass";
            if (c.StartsWith("dirt") || c.StartsWith("mud")) return "dirt";
            if (c.StartsWith("gras")) return "grass";
            if (c.StartsWith("sand")) return "sand";
            if (c.StartsWith("grav")) return "gravel";
            if (c.StartsWith("defa") || c.StartsWith("none")) return null;
            return Words.Spaced(code).ToLower();
        }

        /// <summary>"wood", "grass", "carpet" - the floor's or the ground's surface.</summary>
        private static string Surface(Vector3 at, bool floor)
        {
            if (floor)
            {
                try
                {
                    LotLocation l = LotLocation.Invalid;
                    ulong lot = World.GetLotLocation(at, ref l);
                    string s = Words.Clean(World.GetFloorSurfaceType(lot, at));
                    if (!string.IsNullOrEmpty(s)) return FloorCode(s) ?? "plain";
                }
                catch
                {
                }
            }
            try
            {
                string t = World.GetTerrainSurfaceType(at).ToString();
                t = t.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                if (t == "Default") return floor ? "plain" : "ground";
                return Words.Spaced(t).ToLower();
            }
            catch
            {
                return floor ? "plain" : "ground";
            }
        }

        /// <summary>
        /// Enter (or [): what a left click there does. A Sim or object: its
        /// actions (the mod's accessible pie menu). The ground or a floor: Go
        /// Here, the game's own Terrain.GoHere with the pointer as its
        /// destination, queued as a click queues it. Shift+Enter (or ]): what
        /// a right click does in live mode - the camera centres there.
        ///
        /// Mouse presses made up by the mod reached the 3D view without the
        /// mouse details it reads, and failed ("a null value"), so the click's
        /// effect is done directly instead.
        /// </summary>
        private static void Click(bool right)
        {
            if (right)
            {
                try { CameraController.RequestLerpToTarget(sPoint, 0.3f, false); } catch { }
                Bootstrap.Say("Camera centred here.");
                return;
            }
            Sim sim = Who.Active();
            if (sim == null) { Bootstrap.Say("No Sim is being played right now."); return; }
            string here = WorldWords(sPoint);        // also finds sAtPointer
            if (sAtPointer != null)
            {
                Bootstrap.Log("look mode: actions for " + here);
                if (ReferenceEquals(sAtPointer, sim)) Bootstrap.Say("Your Sim's own actions.");
                MenuReader.OpenActionsFor(sAtPointer);
                return;
            }
            TerrainType ground = TerrainType.All;
            try { ground = World.GetTerrainType(sPoint); } catch { }
            if (ground == TerrainType.WorldSea || ground == TerrainType.WorldPond || ground == TerrainType.LotPond)
            {
                Bootstrap.Say("That is water. Your Sim cannot walk there.");
                return;
            }
            if (ground == TerrainType.LotPool)
            {
                Bootstrap.Say("That is the pool. Use the pool ladder's actions to swim.");
                return;
            }
            try
            {
                Sims3.Gameplay.Interactions.InteractionDefinition def = Sims3.Gameplay.Core.Terrain.GoHere.GetSingleton(sim, sPoint);
                Sims3.Gameplay.Core.Terrain.GoHere go = def.CreateInstance(Sims3.Gameplay.Core.Terrain.Singleton, sim,
                    new Sims3.Gameplay.Interactions.InteractionPriority(Sims3.Gameplay.Interactions.InteractionPriorityLevel.UserDirected),
                    false, true) as Sims3.Gameplay.Core.Terrain.GoHere;
                if (go == null) { Bootstrap.Say("Your Sim cannot go there."); return; }
                go.SetDestination(sPoint, ground == TerrainType.WorldRoad);
                bool queued = sim.InteractionQueue.Add(go);
                Bootstrap.Log("look mode: go here " + sPoint + " -> " + queued);
                Bootstrap.Say(queued ? "Go here." : "Your Sim cannot go there.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("look go here failed: " + ex.Message);
                Bootstrap.Say("Could not send your Sim there.");
            }
        }

        private static string Capital(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
        }
    }
}
