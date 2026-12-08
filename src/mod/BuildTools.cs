// Walls, rooms, floors, doors, windows and roofs, built with the game's own
// build tools - without the mouse.
//
// Sims 4 Access's build helper moves the real mouse for the game's tools. The
// Sims 3 lets a script do better: its 3D view hands every mouse press, drag and
// release to the active build tool through UserToolUtils.ForwardUserToolMouseEvent
// (SceneMgrWindow does exactly this), and World.PickFloorAtWindowPoint turns a
// screen point into a floor position. So: pick the tool the way its build-mode
// button does (or select the product, as clicking it in the catalogue does),
// point the camera down at the area, find each point's screen position by
// refining a guess against PickFloorAtWindowPoint, then press, drag and
// release there. The game's tool does the building, the charging and every
// check, exactly as for a mouse.
//
// Roofs need no mouse at all: World.LotDoAutoRoof roofs every room on the lot,
// as the Auto Roof button does, and World.RemoveAllRoofs takes them off.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Sims3Access
{
    public static class BuildTools
    {
        private static bool sBusy;

        // Tool ids, as BuildController's ToolMessageID.
        private const uint kToolFloorPattern = 2u;
        private const uint kToolObject = 4u;

        private static BuildController Controller()
        {
            try
            {
                FieldInfo f = typeof(BuildController).GetField("sController",
                    BindingFlags.NonPublic | BindingFlags.Static);
                return f == null ? null : f.GetValue(null) as BuildController;
            }
            catch
            {
                return null;
            }
        }

        public static bool InBuildMode()
        {
            return Controller() != null;
        }

        private static bool Begin(string what, string needs)
        {
            if (sBusy) { Bootstrap.Say("Still building. Please wait."); return false; }
            if (Controller() == null)
            {
                Bootstrap.Say(needs + " Press F3 for build mode first.");
                return false;
            }
            sBusy = true;
            Bootstrap.Say("Building " + what + ".");
            return true;
        }

        // ------------------------------------------------------ walls, rooms
        // Every step below is timed by Later (the reader's frame tick), not
        // Simulator.Sleep: build mode pauses the game, and a sleep counts game
        // time - the tool would have waited for ever.

        /// <summary>A straight wall between two grid corners (room=false), or a room with them as opposite corners.</summary>
        public static void Draw(bool room, Vector3 a, Vector3 b, string what)
        {
            if (!Begin(what, "Walls and rooms are built in build mode.")) return;
            int before = Funds();
            try
            {
                // The tool, as its button selects it.
                MethodInfo pick = typeof(BuildController).GetMethod(room ? "OnWallCreateRoomClick" : "OnWallCreateWallClick",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                if (pick == null) { Bootstrap.Say("Could not find the wall tool."); sBusy = false; return; }
                pick.Invoke(Controller(), new object[] { null, null });
            }
            catch (Exception ex)
            {
                Fail(ex);
                return;
            }
            Later.After(120, delegate { Drag(a, b, room ? "room" : "wall", what, before); });
        }

        // ------------------------------------------------------------ floors

        /// <summary>Paint a floor pattern on every tile from tile centre a to tile centre b.</summary>
        public static void PaintFloor(BuildBuyPreset preset, Vector3 a, Vector3 b, string what)
        {
            if (!Begin(what, "Floors are laid in build mode.")) return;
            int before = Funds();
            try { Responder.Instance.BuildModel.SelectBuildPreset(kToolFloorPattern, preset); }
            catch (Exception ex) { Fail(ex); return; }
            Later.After(120, delegate { Drag(a, b, "floor", what, before); });
        }

        // -------------------------------------------------- doors, windows

        /// <summary>Put a door or window in the wall at this edge point; inward points from the cursor's tile to the wall.</summary>
        public static void PlaceWallItem(BuildBuyProduct product, Vector3 edge, Vector3 inward, string what)
        {
            if (!Begin(what, "Doors and windows go in in build mode.")) return;
            int before = Funds();
            try { Responder.Instance.BuildModel.SelectBuildProduct(kToolObject, product); }
            catch (Exception ex) { Fail(ex); return; }
            Later.After(120, delegate
            {
                try
                {
                    // Look down at the wall from a little on the cursor's side,
                    // so the wall's face under the pointer is the near one.
                    Vector3 eye = new Vector3(edge.x - inward.x * 3f, edge.y + 10f, edge.z - inward.z * 3f);
                    CameraController.SetPositionAndTarget(eye, edge);
                }
                catch (Exception ex) { Fail(ex); return; }
                Later.After(400, delegate
                {
                    // A hair on the cursor's side of the wall line.
                    Vector3 aim = new Vector3(edge.x - inward.x * 0.1f, edge.y, edge.z - inward.z * 0.1f);
                    float sx, sy;
                    if (!ScreenOf(aim, out sx, out sy))
                    {
                        Bootstrap.Log("build tools: wall point not found on screen");
                        Bootstrap.Say("Could not find that wall on the screen.");
                        sBusy = false;
                        return;
                    }
                    // Hovering a moment lets the tool snap the item to the wall.
                    Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseMove, sx, sy, 0u);
                    Later.After(60, delegate
                    {
                        Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseMove, sx, sy, 0u);
                        Later.After(60, delegate
                        {
                            uint left = (uint)MouseKeys.kMouseLeft;
                            Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseDown, sx, sy, left);
                            Later.After(50, delegate
                            {
                                Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseUp, sx, sy, left);
                                Later.After(300, delegate { Finish(what, before); });
                            });
                        });
                    });
                });
            });
        }

        // -------------------------------------------------------------- roofs

        public static void Roof(Lot lot)
        {
            if (lot == null) { Bootstrap.Say("There is no lot to roof."); return; }
            if (!Begin("a roof over every room", "Roofs are built in build mode.")) return;
            int before = Funds();
            try
            {
                bool allowed = true;
                try { allowed = World.LotAreRoofChangesAllowed(lot.LotId); } catch { }
                if (!allowed) { Bootstrap.Say("The game does not allow roof changes on this lot."); sBusy = false; return; }
                World.LotDoAutoRoof(lot.LotId);
            }
            catch (Exception ex) { Fail(ex); return; }
            Later.After(400, delegate
            {
                bool any = false;
                try { any = World.HasAnyRoof(lot.LotId); } catch { }
                Bootstrap.Log("build tools: auto roof, any roof now " + any);
                if (!any) { Bootstrap.Say("No roof went on. Roofs need rooms with walls all round."); sBusy = false; return; }
                Finish("roof", before);
            });
        }

        public static void RemoveRoofs(Lot lot)
        {
            if (lot == null) { Bootstrap.Say("There is no lot."); return; }
            if (!Begin("no roofs: removing them all", "Roofs are changed in build mode.")) return;
            int before = Funds();
            try { World.RemoveAllRoofs(lot.LotId); }
            catch (Exception ex) { Fail(ex); return; }
            Later.After(300, delegate { Finish("roof removal", before); });
        }

        // ------------------------------------------------------------ engine

        private static int Funds()
        {
            try { return Who.Active().Household.FamilyFunds; } catch { return 0; }
        }

        private static void Fail(Exception ex)
        {
            Bootstrap.Log("build tools failed: " + ex);
            Bootstrap.Say("Could not build that.");
            sBusy = false;
        }

        /// <summary>The last step: say what it cost, and free the tools for the next job.</summary>
        private static void Finish(string what, int before)
        {
            try
            {
                int cost = before - Funds();
                Bootstrap.Log("build tools: " + what + " done, cost " + cost);
                if (cost > 0) Bootstrap.Say(Capital(what) + " built for " + Words.Money(cost) + ".");
                else if (cost < 0) Bootstrap.Say(Capital(what) + " done. " + Words.Money(-cost) + " back.");
                else Bootstrap.Say(Capital(what) + ": nothing changed that cost money. The spot may be blocked, or need a wall or more room.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("build tools finish failed: " + ex.Message);
            }
            finally
            {
                sBusy = false;
            }
        }

        /// <summary>Point the camera at a and b, then press at a, drag to b and release - one step a frame or two apart.</summary>
        private static void Drag(Vector3 a, Vector3 b, string kind, string what, int before)
        {
            try
            {
                // Look straight down at the area, high enough to see both ends.
                Vector3 mid = new Vector3((a.x + b.x) / 2f, (a.y + b.y) / 2f, (a.z + b.z) / 2f);
                float span = Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.z - b.z));
                CameraController.SetPositionAndTarget(new Vector3(mid.x, mid.y + 12f + span * 1.5f, mid.z - 1f), mid);
            }
            catch (Exception ex) { Fail(ex); return; }
            Later.After(400, delegate
            {
                float ax, ay, bx, by;
                if (!ScreenOf(a, out ax, out ay) || !ScreenOf(b, out bx, out by))
                {
                    Bootstrap.Log("build tools: points not found on screen");
                    Bootstrap.Say("Could not find those tiles on the screen. Try a smaller " + kind + ".");
                    sBusy = false;
                    return;
                }
                uint left = (uint)MouseKeys.kMouseLeft;
                Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseMove, ax, ay, 0u);
                Later.After(40, delegate
                {
                    Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseDown, ax, ay, left);
                    DragStep(1, ax, ay, bx, by, left, what, before);
                });
            });
        }

        private static void DragStep(int i, float ax, float ay, float bx, float by, uint left, string what, int before)
        {
            Later.After(25, delegate
            {
                if (i <= 10)
                {
                    float t = i / 10f;
                    Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseMove, ax + (bx - ax) * t, ay + (by - ay) * t, left);
                    DragStep(i + 1, ax, ay, bx, by, left, what, before);
                    return;
                }
                Forward(UserToolUtils.UserToolMouseEventType.kUserToolMouseUp, bx, by, left);
                Later.After(300, delegate { Finish(what, before); });
            });
        }

        // ------------------------------------------------------------ lists

        /// <summary>Doors (buildCategory 2) or windows (4), cheapest first.</summary>
        public static List<BuildBuyProduct> WallProducts(bool doors)
        {
            List<BuildBuyProduct> found = new List<BuildBuyProduct>();
            List<object> all = null;
            try
            {
                all = UserToolUtils.GetObjectProductListFiltered(uint.MaxValue, doors ? 2u : 4u, ulong.MaxValue, ulong.MaxValue,
                    ulong.MaxValue, 0uL, uint.MaxValue, 0u, 0u);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("door/window list failed: " + ex.Message);
            }
            if (all == null) return found;
            foreach (object o in all)
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                try { if ((p.BuildCategoryFlags & (doors ? 2u : 4u)) == 0) continue; } catch { continue; }
                found.Add(p);
            }
            found.Sort(delegate(BuildBuyProduct a, BuildBuyProduct b) { return a.Price.CompareTo(b.Price); });
            return found;
        }

        /// <summary>Floor patterns of one kind, one per product (its first colour), cheapest first.</summary>
        public static List<BuildBuyPreset> FloorPresets(uint subsort)
        {
            List<BuildBuyPreset> found = new List<BuildBuyPreset>();
            List<object> all = null;
            try { all = UserToolUtils.GetFloorPatternPresetListByType(subsort); }
            catch (Exception ex) { Bootstrap.Log("floor list failed: " + ex.Message); }
            if (all == null) return found;
            List<string> seen = new List<string>();
            foreach (object o in all)
            {
                BuildBuyPreset p = o as BuildBuyPreset;
                if (p == null || p.Product == null) continue;
                string name = null;
                try { name = Words.Clean(p.Product.CatalogName); } catch { }
                if (string.IsNullOrEmpty(name) || seen.Contains(name)) continue;
                seen.Add(name);
                found.Add(p);
            }
            found.Sort(delegate(BuildBuyPreset a, BuildBuyPreset b) { return a.Product.Price.CompareTo(b.Product.Price); });
            return found;
        }

        private static void Forward(UserToolUtils.UserToolMouseEventType type, float x, float y, uint button)
        {
            UserToolUtils.ForwardUserToolMouseEvent(type, x, y, button, 0u);
        }

        /// <summary>
        /// The screen point over a floor position: start at the middle of the
        /// window and refine with Newton steps, each measuring how the picked
        /// floor point moves per pixel. A few steps reach a few centimetres.
        /// </summary>
        internal static bool ScreenOf(Vector3 target, out float sx, out float sy)
        {
            Rect area = UIManager.GetMainWindow().Area;
            float w = area.Width, h = area.Height;
            sx = w / 2f; sy = h / 2f;
            const float d = 6f;
            for (int iter = 0; iter < 12; iter++)
            {
                Vector3 p0 = Vector3.Zero, p1 = Vector3.Zero, p2 = Vector3.Zero;
                if (!World.PickFloorAtWindowPoint((int)sx, (int)sy, ref p0)) return false;
                float ex = target.x - p0.x, ez = target.z - p0.z;
                if (ex * ex + ez * ez < 0.01f) return true;
                if (!World.PickFloorAtWindowPoint((int)(sx + d), (int)sy, ref p1)) return false;
                if (!World.PickFloorAtWindowPoint((int)sx, (int)(sy + d), ref p2)) return false;
                float j00 = (p1.x - p0.x) / d, j01 = (p2.x - p0.x) / d;
                float j10 = (p1.z - p0.z) / d, j11 = (p2.z - p0.z) / d;
                float det = j00 * j11 - j01 * j10;
                if (Math.Abs(det) < 1e-6f) return false;
                float u = (ex * j11 - j01 * ez) / det;
                float v = (j00 * ez - j10 * ex) / det;
                sx = Math.Max(1f, Math.Min(w - 2f, sx + u));
                sy = Math.Max(1f, Math.Min(h - 2f, sy + v));
            }
            Vector3 last = Vector3.Zero;
            if (!World.PickFloorAtWindowPoint((int)sx, (int)sy, ref last)) return false;
            float fx = target.x - last.x, fz = target.z - last.z;
            return fx * fx + fz * fz < 0.09f;
        }

        private static string Capital(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
        }
    }
}
