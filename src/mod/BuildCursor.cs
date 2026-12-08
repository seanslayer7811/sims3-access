// The build cursor (Ctrl+Alt+B), after Sims 4 Access's: a tile-by-tile
// cursor on the lot for placing the object picked in the catalogue.
//
// Arrows move one tile (Up is north); each tile says what stands on it, when
// you enter another room or go outside, walls and doors on its sides, and
// whether the chosen object fits there at its facing. R / Shift+R turn it,
// Enter buys and places it on this tile - or, if it does not fit, says why and
// the nearest spot where it does, and a second Enter places it there. Space
// re-reads the tile, 1-6 read details, Home jumps to the last placed object,
// Delete sells the object here (press twice), Page Up / Page Down change floor,
// Escape or Backspace turn the cursor off.
//
// Everything is the game's own geometry: LotLocation tiles and the world
// position of their corners (so rotated lots work), WallExistsBetween for
// walls, the lot's Door objects for doorways, and TestObjectPlacement - with
// its error list - for "fits", tested on an out-of-world copy of the object
// exactly as buy mode does before it lets go of one.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Sims3Access
{
    public class BuildCursor
    {
        private static readonly string[] kFacing = { "north", "east", "south", "west" };

        public Lot Lot;
        public ulong LotId;
        public int X, Z, Level;
        public BuildBuyProduct Product;
        public BuildBuyProduct WallItem;   // a door or window, put in the wall the cursor faces
        public BuildBuyPreset FloorPreset; // a floor pattern, painted with F
        public int Facing;                 // 0 north, 1 east, 2 south, 3 west
        private GameObject mMoving;        // M: the object being moved

        private Vector3 mAxisX, mAxisZ;    // world direction of +1 tile in X and in Z
        private float mStep = 1f;
        private int[] mDx = new int[4], mDz = new int[4];   // grid step per compass direction
        private GameObject mProbe;         // out-of-world copy used to test fits
        private int mRoom = int.MinValue;
        private bool mOffer;               // an alternative spot is on offer
        private int mOfferX, mOfferZ, mOfferFacing;
        private GameObject mSellPending;
        private DateTime mSellAt;

        // ------------------------------------------------------------ start

        public static BuildCursor Start(BuildBuyProduct product)
        {
            Sim sim = Who.Active();
            Lot lot = null;
            try { lot = LotManager.ActiveLot; } catch { }
            if (lot == null || lot.IsWorldLot) { try { lot = sim == null ? null : sim.LotHome; } catch { } }
            if (lot == null)
            {
                Bootstrap.Say("There is no lot to place things on.");
                return null;
            }
            BuildCursor c = new BuildCursor();
            c.Lot = lot;
            c.LotId = lot.LotId;
            c.Product = product;

            // Start where the Sim stands if on this lot, else at the front door,
            // else the lot's centre.
            Vector3 start = lot.Position;
            try
            {
                if (sim != null && sim.LotCurrent != null && sim.LotCurrent.LotId == lot.LotId) start = sim.Position;
                else
                {
                    Door front = lot.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault);
                    if (front != null) start = front.Position;
                }
            }
            catch
            {
            }
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(start, ref at);
            if (at == LotLocation.Invalid)
            {
                Bootstrap.Say("Could not find a tile to start on.");
                return null;
            }
            c.X = at.mX; c.Z = at.mZ; c.Level = at.mLevel;
            if (!c.WorkOutAxes()) { Bootstrap.Say("Could not read this lot's grid."); return null; }
            c.MakeProbe();
            return c;
        }

        /// <summary>
        /// The lot grid's own axes in the world, from tile corner positions,
        /// and which grid step is north, east, south and west. North is world
        /// +Z, east world +X; on a rotated lot the nearest grid direction wins.
        /// </summary>
        private bool WorkOutAxes()
        {
            Vector3 p0 = Corner(X, Z), px = Corner(X + 1, Z), pz = Corner(X, Z + 1);
            Vector3 ax = px - p0, az = pz - p0;
            mStep = ax.Length();
            if (mStep < 0.01f || az.Length() < 0.01f) return false;
            mAxisX = new Vector3(ax.x / mStep, 0f, ax.z / mStep);
            float sz = az.Length();
            mAxisZ = new Vector3(az.x / sz, 0f, az.z / sz);
            // Candidate grid steps and their world directions.
            int[] cdx = { 1, -1, 0, 0 }, cdz = { 0, 0, 1, -1 };
            Vector3[] want = { new Vector3(0, 0, 1), new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(-1, 0, 0) };
            for (int d = 0; d < 4; d++)
            {
                float best = float.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = new Vector3(mAxisX.x * cdx[k] + mAxisZ.x * cdz[k], 0f, mAxisX.z * cdx[k] + mAxisZ.z * cdz[k]);
                    float dot = v.x * want[d].x + v.z * want[d].z;
                    if (dot > best) { best = dot; mDx[d] = cdx[k]; mDz[d] = cdz[k]; }
                }
            }
            return true;
        }

        private void MakeProbe()
        {
            if (Product == null) return;
            BuildBuyProduct product = Product;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try
                {
                    GameObject probe = Sims3.Gameplay.GlobalFunctions.CreateObject(product.ProductResourceKey,
                        Vector3.OutOfWorld, 0, Vector3.UnitZ) as GameObject;
                    // Turned off before this ran: do not leave the copy behind.
                    if (mStopped) { if (probe != null) probe.Destroy(); return; }
                    mProbe = probe;
                }
                catch (Exception ex)
                {
                    Bootstrap.Log("cursor probe failed: " + ex.Message);
                }
            }));
        }

        private bool mStopped;

        public void Stop()
        {
            mStopped = true;
            GameObject probe = mProbe;
            mProbe = null;
            if (probe == null) return;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { probe.Destroy(); } catch { }
            }));
        }

        // ------------------------------------------------------- geometry

        private LotLocation Loc(int x, int z)
        {
            return new LotLocation(x, z, (sbyte)Level, 0);
        }

        private Vector3 Corner(int x, int z)
        {
            Vector3 p = Vector3.Zero;
            World.GetWorldPosition(LotId, Loc(x, z), ref p);
            return p;
        }

        private Vector3 Centre(int x, int z)
        {
            Vector3 c = Corner(x, z);
            return new Vector3(c.x + (mAxisX.x + mAxisZ.x) * mStep * 0.5f, c.y,
                               c.z + (mAxisX.z + mAxisZ.z) * mStep * 0.5f);
        }

        private Vector3 FacingVector(int facing)
        {
            return new Vector3(mAxisX.x * mDx[facing] + mAxisZ.x * mDz[facing], 0f,
                               mAxisX.z * mDx[facing] + mAxisZ.z * mDz[facing]);
        }

        private bool OnLot(int x, int z)
        {
            LotLocation l = LotLocation.Invalid;
            try { return World.GetLotLocation(Centre(x, z), ref l) == LotId; }
            catch { return false; }
        }

        private int RoomAt(int x, int z)
        {
            try { return World.GetRoomId(LotId, Loc(x, z)); } catch { return 0; }
        }

        /// <summary>The tile an object stands on, or false if it is elsewhere.</summary>
        private bool TileOf(GameObject o, out int x, out int z, out int level)
        {
            x = z = level = 0;
            try
            {
                LotLocation l = LotLocation.Invalid;
                if (World.GetLotLocation(o.Position, ref l) != LotId) return false;
                x = l.mX; z = l.mZ; level = l.mLevel;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string NameOf(GameObject o)
        {
            string n = null;
            try { n = Words.Clean(o.GetLocalizedName()); } catch { }
            if (string.IsNullOrEmpty(n) || n.StartsWith("*")) return null;
            return n;
        }

        /// <summary>What stands on a tile: furniture first, Sims too. Doors and windows are wall parts.</summary>
        private List<GameObject> ObjectsOn(int x, int z)
        {
            List<GameObject> found = new List<GameObject>();
            GameObject[] all = null;
            try { all = Lot.GetObjects<GameObject>(); } catch { }
            if (all == null) return found;
            foreach (GameObject o in all)
            {
                if (o == null || o is Door || IsWindow(o)) continue;
                try { if (o.HasBeenDestroyed || !o.InWorld) continue; } catch { continue; }
                int ox, oz, ol;
                if (!TileOf(o, out ox, out oz, out ol)) continue;
                if (ox == x && oz == z && ol == Level && NameOf(o) != null) found.Add(o);
            }
            // Things on a surface (a lamp on a table) first: Delete sells those first.
            found.Sort(delegate(GameObject a, GameObject b)
            {
                bool pa = false, pb = false;
                try { pa = a.Parent != null; } catch { }
                try { pb = b.Parent != null; } catch { }
                return pb.CompareTo(pa);
            });
            return found;
        }

        // ------------------------------------------------------- speech

        private string ObjectsWords(int x, int z)
        {
            List<GameObject> here = ObjectsOn(x, z);
            if (here.Count == 0) return "Empty";
            List<string> names = new List<string>();
            foreach (GameObject o in here)
            {
                string n = NameOf(o);
                if (o is Sim) n = "Sim " + n;
                else n += ScanScreen.StateWords(o);
                if (!names.Contains(n)) names.Add(n);
            }
            return string.Join(", ", names.ToArray());
        }

        private string FloorWords(int x, int z)
        {
            int room = RoomAt(x, z);
            string where = room == 0 ? "outside" : "inside";
            try
            {
                if (Level > Buy.GroundLevel(Lot) && !World.HasSolidFloor(LotId, Loc(x, z))) where += ", no floor";
            }
            catch
            {
            }
            return where;
        }

        private static bool IsWindow(GameObject o)
        {
            try { return o.GetType().Name.Contains("Window"); } catch { return false; }
        }

        private List<GameObject> WindowsOnLot()
        {
            List<GameObject> found = new List<GameObject>();
            GameObject[] all = null;
            try { all = Lot.GetObjects<GameObject>(); } catch { }
            if (all == null) return found;
            foreach (GameObject o in all)
            {
                if (o != null && IsWindow(o)) found.Add(o);
            }
            return found;
        }

        /// <summary>Walls and doors on each side of a tile: "wall north, door east".</summary>
        private string WallWords(int x, int z, bool sayNone)
        {
            List<string> parts = new List<string>();
            Door[] doors = null;
            try { doors = Lot.GetObjects<Door>(); } catch { }
            List<GameObject> windows = WindowsOnLot();
            Vector3 centre = Centre(x, z);
            for (int d = 0; d < 4; d++)
            {
                int nx = x + mDx[d], nz = z + mDz[d];
                bool wall = false;
                try { wall = World.WallExistsBetween(LotId, Loc(x, z), Loc(nx, nz)); } catch { }
                // A doorway sits on the edge between the two tiles.
                Vector3 f = FacingVector(d);
                Vector3 edge = new Vector3(centre.x + f.x * mStep * 0.5f, centre.y, centre.z + f.z * mStep * 0.5f);
                bool door = false;
                if (doors != null)
                {
                    foreach (Door dr in doors)
                    {
                        try
                        {
                            Vector3 p = dr.Position;
                            float dx = p.x - edge.x, dz = p.z - edge.z;
                            if (dx * dx + dz * dz < mStep * mStep * 0.2f && Math.Abs(p.y - edge.y) < 1.5f) { door = true; break; }
                        }
                        catch
                        {
                        }
                    }
                }
                bool window = false;
                if (!door && wall && windows != null)
                {
                    foreach (GameObject w in windows)
                    {
                        try
                        {
                            Vector3 p = w.Position;
                            float dx = p.x - edge.x, dz = p.z - edge.z;
                            if (dx * dx + dz * dz < mStep * mStep * 0.2f) { window = true; break; }
                        }
                        catch
                        {
                        }
                    }
                }
                if (door) parts.Add("door " + kFacing[d]);
                else if (window) parts.Add("window " + kFacing[d]);
                else if (wall)
                {
                    // Outdoors on both sides it is as likely a fence (Sims 4 Access says so too).
                    bool outdoors = RoomAt(x, z) == 0 && RoomAt(nx, nz) == 0;
                    parts.Add((outdoors ? "wall or fence " : "wall ") + kFacing[d]);
                }
            }
            if (parts.Count == 0) return sayNone ? "No walls or doors around this tile" : null;
            return Capital(string.Join(", ", parts.ToArray()));
        }

        /// <summary>Does the chosen object fit here at this facing, and if not, why.</summary>
        private string FitWords(int x, int z, int facing)
        {
            if (Product == null) return null;
            if (mProbe == null) return "checking the object";
            bool ok;
            string why = null;
            try
            {
                uint n = 0;
                ObjectPlacementError[] errors = new ObjectPlacementError[4];
                ok = World.TestObjectPlacement(mProbe.ObjectId, TestObjectPlacementBooleans.None,
                    Centre(x, z), Quaternion.MakeFromForwardVector(FacingVector(facing)), 4, ref n, ref errors);
                if (!ok && n > 0)
                {
                    switch ((ObjectPlacementError.Type)(int)errors[0].mType)
                    {
                        case ObjectPlacementError.Type.BlockedByWall: why = "a wall is in the way"; break;
                        case ObjectPlacementError.Type.BlockedByObject: why = "something is in the way"; break;
                        case ObjectPlacementError.Type.OutOfBounds: why = "it would go off the lot or onto a bad spot"; break;
                    }
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("fit test failed: " + ex.Message);
                return null;
            }
            return ok ? "fits facing " + kFacing[facing]
                      : "does not fit facing " + kFacing[facing] + (why == null ? "" : ", " + why);
        }

        /// <summary>The tile, as spoken after each move.</summary>
        public string Describe(bool announceRoom)
        {
            List<string> parts = new List<string>();
            int room = RoomAt(X, Z);
            if (announceRoom && room != mRoom)
            {
                parts.Add(room == 0 ? "Outside" : "Entering " + Buy.DescribeRoom(Lot, room).ToLower());
            }
            mRoom = room;
            parts.Add(ObjectsWords(X, Z));
            string walls = WallWords(X, Z, false);
            if (walls != null) parts.Add(walls);
            string fit = FitWords(X, Z, Facing);
            if (fit != null) parts.Add(fit);
            return string.Join(". ", parts.ToArray()) + ".";
        }

        private static string Capital(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
        }

        // ------------------------------------------------------- actions

        public void Move(int direction)
        {
            int nx = X + mDx[direction], nz = Z + mDz[direction];
            if (!OnLot(nx, nz)) { Bootstrap.Say("Edge of the lot."); return; }
            X = nx; Z = nz;
            mOffer = false;
            mSellPending = null;
            Bootstrap.Say(Describe(true));
        }

        public void ChangeFloor(int delta)
        {
            int lo = 0, hi = 0;
            try
            {
                LotDisplayLevelInfo info = World.LotGetDisplayLevelInfo(LotId);
                lo = info.mMin; hi = info.mMax;
            }
            catch
            {
            }
            int next = Level + delta;
            if (next < lo || next > hi) { Bootstrap.Say(delta > 0 ? "No floor above." : "No floor below."); return; }
            Level = next;
            mRoom = int.MinValue;
            mOffer = false;
            try { World.LotSetDisplayLevel(LotId, Level); } catch { }
            Bootstrap.Say(LevelWords(Level) + ". " + Describe(true));
        }

        private string LevelWords(int level)
        {
            return Buy.FloorName(Lot, level);
        }

        public void Rotate(int delta)
        {
            Facing = ((Facing + delta) % 4 + 4) % 4;
            mOffer = false;
            if (WallItem != null)
            {
                bool wall = false;
                try { wall = World.WallExistsBetween(LotId, Loc(X, Z), Loc(X + mDx[Facing], Z + mDz[Facing])); } catch { }
                Bootstrap.Say("Facing " + kFacing[Facing] + (wall ? ", a wall." : ", no wall."));
                return;
            }
            string fit = mMoving != null ? null : FitWords(X, Z, Facing);
            Bootstrap.Say("Facing " + kFacing[Facing] + (fit == null ? "." : ", " + fit + "."));
        }

        /// <summary>Enter: buy and place here, or take the spot on offer.</summary>
        public void Place()
        {
            if (mMoving != null) { MoveKey(); return; }
            if (WallItem != null) { PlaceWallItem(); return; }
            if (Product == null)
            {
                Bootstrap.Say(FloorPreset != null ? "Mark a corner with S, move, then F paints the floor."
                                                  : "Choose an object in the catalogue first, then press Ctrl+Alt+B.");
                return;
            }
            if (mProbe == null) { Bootstrap.Say("Still preparing the object. Try again in a moment."); return; }
            string name = Words.Clean(Product.CatalogName);
            if (mOffer)
            {
                mOffer = false;
                X = mOfferX; Z = mOfferZ; Facing = mOfferFacing;
                Buy.PurchaseAt(Product, Centre(X, Z), FacingVector(Facing), "facing " + kFacing[Facing]);
                return;
            }
            Vector3 fwd = FacingVector(Facing);
            bool fits = false;
            try { fits = World.TestObjectPlacement(mProbe.ObjectId, TestObjectPlacementBooleans.None, Centre(X, Z), fwd); } catch { }
            if (fits)
            {
                Buy.PurchaseAt(Product, Centre(X, Z), fwd, "here, facing " + kFacing[Facing]);
                return;
            }
            // Nearest tile and facing that fits, current facing first.
            string why = FitWords(X, Z, Facing);
            for (int r = 1; r <= 6; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                        int tx = X + dx, tz = Z + dz;
                        if (!OnLot(tx, tz)) continue;
                        for (int k = 0; k < 4; k++)
                        {
                            int f = (Facing + k) % 4;
                            bool ok = false;
                            try { ok = World.TestObjectPlacement(mProbe.ObjectId, TestObjectPlacementBooleans.None, Centre(tx, tz), FacingVector(f)); } catch { }
                            if (!ok) continue;
                            mOffer = true;
                            mOfferX = tx; mOfferZ = tz; mOfferFacing = f;
                            Bootstrap.Say(Capital(name) + " " + (why ?? "does not fit here") + ". It fits " + Offset(tx - X, tz - Z) +
                                          ", facing " + kFacing[f] + ". Press Enter again to place it there, or move to cancel.");
                            return;
                        }
                    }
                }
            }
            Bootstrap.Say(Capital(name) + " " + (why ?? "does not fit here") + ", and nowhere within 6 tiles either.");
        }

        /// <summary>A grid offset as compass words: "2 east and 1 north".</summary>
        private string Offset(int gx, int gz)
        {
            // North and east are perpendicular unit grid steps, so the offset
            // in each is its projection onto that step.
            int north = gx * mDx[0] + gz * mDz[0];
            int east = gx * mDx[1] + gz * mDz[1];
            List<string> p = new List<string>();
            if (east != 0) p.Add(Math.Abs(east) + (east > 0 ? " east" : " west"));
            if (north != 0) p.Add(Math.Abs(north) + (north > 0 ? " north" : " south"));
            return p.Count == 0 ? "here" : string.Join(" and ", p.ToArray());
        }

        /// <summary>Delete: sell the object here; the first press asks, the second sells.</summary>
        public void Sell()
        {
            List<GameObject> here = ObjectsOn(X, Z);
            GameObject target = null;
            foreach (GameObject o in here)
            {
                if (o is Sim) continue;
                string type = o.GetType().Name;
                if (type.Contains("Window") || type.Contains("Stair") || type.Contains("Mailbox") ||
                    type.Contains("TrashcanOutside") || type.Contains("Door")) continue;
                target = o;
                break;
            }
            if (target == null) { Bootstrap.Say("Nothing here to sell."); return; }
            string name = NameOf(target);
            bool busy = false;
            try { busy = target.InUse; } catch { }
            if (busy) { Bootstrap.Say(name + " is being used. Finish with it first."); return; }
            if (!ReferenceEquals(mSellPending, target) || (DateTime.Now - mSellAt).TotalSeconds > 6)
            {
                mSellPending = target;
                mSellAt = DateTime.Now;
                int value = 0;
                try { value = target.Value; } catch { }
                Bootstrap.Say("Sell " + name + " for " + Words.Money(value) + "? Press Delete again to sell.");
                return;
            }
            mSellPending = null;
            Buy.Sell(target);
        }

        // ------------------------------------------------- walls and rooms

        private bool mMarked;
        private int mMarkX, mMarkZ;

        /// <summary>S: mark the start of a wall or room at this tile.</summary>
        public void MarkStart()
        {
            mMarked = true;
            mMarkX = X; mMarkZ = Z;
            Bootstrap.Say(FloorPreset != null ? "Corner marked here. Move to the opposite corner, then F paints the floor."
                                              : "Start marked here. Move to the other end, then D for a wall, Shift+D for a room.");
        }

        /// <summary>D: a straight wall along the grid from the mark to here.</summary>
        public void DrawWall()
        {
            if (!mMarked) { Bootstrap.Say("Mark the start first with S."); return; }
            int dx = X - mMarkX, dz = Z - mMarkZ;
            if (dx != 0 && dz != 0)
            {
                Bootstrap.Say("A wall runs straight north-south or east-west. Shift+D builds a room between the two corners instead.");
                return;
            }
            if (dx == 0 && dz == 0) { Bootstrap.Say("The wall needs to be at least one tile long."); return; }
            int tiles = Math.Abs(dx) + Math.Abs(dz);
            BuildTools.Draw(false, Corner(mMarkX, mMarkZ), Corner(X, Z), "a wall " + tiles + (tiles == 1 ? " tile" : " tiles") + " long");
        }

        /// <summary>Shift+D: a room covering every tile from the mark to here.</summary>
        public void DrawRoom()
        {
            if (!mMarked) { Bootstrap.Say("Mark one corner first with S."); return; }
            int x0 = Math.Min(X, mMarkX), x1 = Math.Max(X, mMarkX) + 1;
            int z0 = Math.Min(Z, mMarkZ), z1 = Math.Max(Z, mMarkZ) + 1;
            BuildTools.Draw(true, Corner(x0, z0), Corner(x1, z1),
                "a room " + (x1 - x0) + " by " + (z1 - z0) + " tiles");
        }

        /// <summary>F: paint the chosen floor on every tile from the mark to here.</summary>
        public void PaintFloor()
        {
            if (FloorPreset == null) { Bootstrap.Say("Choose a floor first: Ctrl+Alt+H, Build tools, Floors."); return; }
            int x0 = mMarked ? Math.Min(X, mMarkX) : X, x1 = mMarked ? Math.Max(X, mMarkX) : X;
            int z0 = mMarked ? Math.Min(Z, mMarkZ) : Z, z1 = mMarked ? Math.Max(Z, mMarkZ) : Z;
            int w = x1 - x0 + 1, h = z1 - z0 + 1;
            string what = w * h == 1 ? "floor on this tile" : "floor " + w + " by " + h + " tiles";
            BuildTools.PaintFloor(FloorPreset, Centre(x0, z0), Centre(x1, z1), what);
        }

        /// <summary>Enter with a door or window: into the wall the cursor faces.</summary>
        private void PlaceWallItem()
        {
            int nx = X + mDx[Facing], nz = Z + mDz[Facing];
            bool wall = false;
            try { wall = World.WallExistsBetween(LotId, Loc(X, Z), Loc(nx, nz)); } catch { }
            if (!wall)
            {
                Bootstrap.Say("No wall " + kFacing[Facing] + " of this tile. R turns to face a wall.");
                return;
            }
            Vector3 c = Centre(X, Z);
            Vector3 f = FacingVector(Facing);
            Vector3 edge = new Vector3(c.x + f.x * mStep * 0.5f, c.y, c.z + f.z * mStep * 0.5f);
            BuildTools.PlaceWallItem(WallItem, edge, f, Words.Clean(WallItem.CatalogName) + " in the " + kFacing[Facing] + " wall");
        }

        /// <summary>The room id under the cursor (0 outside).</summary>
        public int CurrentRoom { get { return RoomAt(X, Z); } }

        // ----------------------------------------------------------- move (M)

        /// <summary>M: pick up the object here; M (or Enter) again on another tile puts it down.</summary>
        public void MoveKey()
        {
            if (mMoving == null)
            {
                GameObject target = MovableHere();
                if (target == null) { Bootstrap.Say("Nothing here to move."); return; }
                bool busy = false;
                try { busy = target.InUse; } catch { }
                if (busy) { Bootstrap.Say(NameOf(target) + " is being used. Finish with it first."); return; }
                mMoving = target;
                Bootstrap.Say("Moving " + NameOf(target) + ". Go to the new tile, R turns it, M puts it down. Escape cancels.");
                return;
            }
            GameObject o = mMoving;
            Vector3 pos = Centre(X, Z), fwd = FacingVector(Facing);
            bool ok = false;
            uint n = 0;
            ObjectPlacementError[] errors = new ObjectPlacementError[4];
            try
            {
                ok = World.TestObjectPlacement(o.ObjectId, TestObjectPlacementBooleans.None, pos,
                    Quaternion.MakeFromForwardVector(fwd), 4, ref n, ref errors);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("move test failed: " + ex.Message);
            }
            if (!ok)
            {
                Bootstrap.Say(NameOf(o) + " does not fit here facing " + kFacing[Facing] + ". Try another tile, R turns it, Escape cancels.");
                return;
            }
            try
            {
                o.SetPosition(pos);
                o.SetForward(fwd);
                mMoving = null;
                Bootstrap.Log("cursor moved " + NameOf(o) + " to " + pos);
                Bootstrap.Say(NameOf(o) + " moved here, facing " + kFacing[Facing] + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("move failed: " + ex.Message);
                Bootstrap.Say("Could not move it. It stays where it was.");
                mMoving = null;
            }
        }

        /// <summary>Escape while moving: cancel the move. False if nothing was being moved.</summary>
        public bool CancelMove()
        {
            if (mMoving == null) return false;
            Bootstrap.Say("Move cancelled. " + NameOf(mMoving) + " stays where it was.");
            mMoving = null;
            return true;
        }

        private GameObject MovableHere()
        {
            foreach (GameObject o in ObjectsOn(X, Z))
            {
                if (o is Sim) continue;
                string type = o.GetType().Name;
                if (type.Contains("Stair") || type.Contains("Mailbox") || type.Contains("TrashcanOutside")) continue;
                return o;
            }
            return null;
        }

        /// <summary>Ctrl+Alt+[ or ]: turn the object placed last a quarter turn.</summary>
        public static void TurnLastPlaced(int delta)
        {
            GameObject o = Buy.LastBought;
            if (o == null) { Bootstrap.Say("Nothing placed yet."); return; }
            try
            {
                Vector3 f = o.ForwardVector;
                // Seen from above with east +X and north +Z: right takes north to east.
                Vector3 turned = delta > 0 ? new Vector3(f.z, 0f, -f.x) : new Vector3(-f.z, 0f, f.x);
                bool ok = World.TestObjectPlacement(o.ObjectId, TestObjectPlacementBooleans.None, o.Position, turned);
                if (!ok) { Bootstrap.Say("It does not fit turned that way."); return; }
                o.SetForward(turned);
                Bootstrap.Say(Words.Clean(o.GetLocalizedName()) + " turned " + (delta > 0 ? "right." : "left."));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("turn last failed: " + ex.Message);
                Bootstrap.Say("Could not turn it.");
            }
        }

        /// <summary>Home: jump to the object placed last.</summary>
        public void JumpToLast()
        {
            GameObject last = Buy.LastBought;
            int x, z, l;
            if (last == null || !TileOf(last, out x, out z, out l)) { Bootstrap.Say("Nothing placed yet."); return; }
            bool newFloor = l != Level;
            X = x; Z = z; Level = l;
            mOffer = false;
            mSellPending = null;
            if (newFloor)
            {
                mRoom = int.MinValue;
                try { World.LotSetDisplayLevel(LotId, Level); } catch { }
            }
            Bootstrap.Say("Last placed. " + (newFloor ? LevelWords(Level) + ". " : "") + Describe(true));
        }

        // ------------------------------------------------------- details 1-6

        public void Detail(int n)
        {
            switch (n)
            {
                case 1:
                    Bootstrap.Say(ObjectsWords(X, Z) + "."); return;
                case 2:
                    {
                        string surface = null;
                        try { surface = Words.Clean(World.GetFloorSurfaceType(LotId, Centre(X, Z))); } catch { }
                        Bootstrap.Say(Capital(FloorWords(X, Z)) + (string.IsNullOrEmpty(surface) ? "" : ", " + surface) + ", " + LevelWords(Level).ToLower() + ".");
                        return;
                    }
                case 3:
                    Bootstrap.Say(WallWords(X, Z, true) + "."); return;
                case 4:
                    Bootstrap.Say(Nearby()); return;
                case 5:
                    {
                        if (mMoving != null) { Bootstrap.Say("Moving " + NameOf(mMoving) + ", facing " + kFacing[Facing] + "."); return; }
                        if (WallItem != null)
                        {
                            Bootstrap.Say(Words.Clean(WallItem.CatalogName) + ", " + Words.Money((int)WallItem.Price) +
                                          ", goes in the wall " + kFacing[Facing] + " of this tile.");
                            return;
                        }
                        if (FloorPreset != null)
                        {
                            Bootstrap.Say("Floor " + Words.Clean(FloorPreset.Product.CatalogName) + ", " +
                                          Words.Money((int)FloorPreset.Product.Price) + " a tile" +
                                          (mMarked ? ". Corner marked" : ". No corner marked") + ".");
                            return;
                        }
                        if (Product == null) { Bootstrap.Say("No object chosen. Pick one in the catalogue first."); return; }
                        string fit = FitWords(X, Z, Facing);
                        Bootstrap.Say(Words.Clean(Product.CatalogName) + ", " + Words.Money((int)Product.Price) +
                                      ", facing " + kFacing[Facing] + (fit == null ? "." : ", " + fit + "."));
                        return;
                    }
                case 6:
                    Bootstrap.Say(Position()); return;
            }
        }

        private string Nearby()
        {
            GameObject[] all = null;
            try { all = Lot.GetObjects<GameObject>(); } catch { }
            List<string> said = new List<string>();
            if (all != null)
            {
                foreach (GameObject o in all)
                {
                    if (o == null || o is Door) continue;
                    int ox, oz, ol;
                    if (!TileOf(o, out ox, out oz, out ol) || ol != Level) continue;
                    if (Math.Abs(ox - X) > 3 || Math.Abs(oz - Z) > 3 || (ox == X && oz == Z)) continue;
                    string n = NameOf(o);
                    if (n == null) continue;
                    string s = n + ", " + Offset(ox - X, oz - Z);
                    if (!said.Contains(s)) said.Add(s);
                    if (said.Count >= 12) break;
                }
            }
            return said.Count == 0 ? "Nothing within 3 tiles." : "Within 3 tiles: " + string.Join(". ", said.ToArray()) + ".";
        }

        private string Position()
        {
            string where = "Tile " + X + ", " + Z + ", " + LevelWords(Level).ToLower();
            try
            {
                Door front = Lot.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault);
                int fx, fz, fl;
                if (front != null && TileOf(front, out fx, out fz, out fl))
                {
                    where += ". The front door is " + Offset(fx - X, fz - Z);
                    // The street lies past the front door, seen from the lot's middle.
                    LotLocation mid = LotLocation.Invalid;
                    World.GetLotLocation(Lot.Position, ref mid);
                    if (mid != LotLocation.Invalid)
                    {
                        where += ". The street is probably on the " + StrongestDirection(fx - mid.mX, fz - mid.mZ) + " side";
                    }
                }
            }
            catch
            {
            }
            return where + ".";
        }

        private string StrongestDirection(int gx, int gz)
        {
            int north = gx * mDx[0] + gz * mDz[0];
            int east = gx * mDx[1] + gz * mDz[1];
            if (Math.Abs(north) >= Math.Abs(east)) return north >= 0 ? "north" : "south";
            return east >= 0 ? "east" : "west";
        }

        /// <summary>Said when the cursor turns on.</summary>
        public string Intro()
        {
            string what;
            string keys;
            if (WallItem != null)
            {
                what = Words.Clean(WallItem.CatalogName) + ", " + Words.Money((int)WallItem.Price);
                keys = "Arrows move, R turns to face a wall, Enter puts it in that wall";
            }
            else if (FloorPreset != null)
            {
                what = "Floor " + Words.Clean(FloorPreset.Product.CatalogName) + ", " + Words.Money((int)FloorPreset.Product.Price) + " a tile";
                keys = "Arrows move, S marks a corner, F paints every tile from the mark to here, or this tile alone without a mark";
            }
            else
            {
                what = Product == null ? "No object chosen, so this explores, moves and sells"
                                       : Words.Clean(Product.CatalogName) + ", " + Words.Money((int)Product.Price);
                keys = "Arrows move, R turns, Enter places, M moves an object, Delete sells";
                if (BuildTools.InBuildMode()) keys += ", S marks a corner, D draws a wall to here, Shift+D builds a room";
            }
            return "Build cursor on. " + what + ". " + LevelWords(Level) + ". " + keys +
                   ", 1 to 6 read details, Escape turns it off. " + Describe(true);
        }
    }
}
