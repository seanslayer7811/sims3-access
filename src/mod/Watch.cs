// Keeping up with the Sim: saying what they are doing as it changes, and
// keeping the camera on them.
//
// Both are things a sighted player gets for free by glancing at the screen -
// the action queue in the corner shows what the Sim is doing, and the camera
// stays wherever they left it looking. Neither is available without sight, so
// both are driven from the reader's regular tick.
using System;
using Sims3.SimIFace;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Sims3Access
{
    public static class Watch
    {
        private static InteractionInstance sLast;
        private static string sLastSaid;

        private static bool sFollowing;
        private static Sim sFollowed;
        private static bool sFollowWarned;

        /// <summary>Called a few times a second from the reader.</summary>
        public static void Tick()
        {
            // Notifications first, and whether or not a Sim is selected: they are
            // the game telling you what just happened.
            try { Notices.Tick(); }
            catch (Exception ex) { Bootstrap.Log("notices failed: " + ex.Message); }

            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null) return;

            AnnounceAction(sim);
            AnnounceSpeed();
            if (sFollowing) KeepFollowing(sim);
        }

        // ---------------------------------------------------------------- speed

        private static bool sSpeedKnown;
        private static Gameflow.GameSpeed sSpeed;

        /// <summary>
        /// Say the game speed whenever it changes - from the game's pause keys
        /// (P, 0, backtick, Pause), its 1 to 4, or the game pausing itself for a
        /// dialog. The
        /// speed dial is on screen for a sighted player; this is the same fact.
        /// The first reading is taken silently so loading in says nothing.
        /// </summary>
        private static void AnnounceSpeed()
        {
            Gameflow.GameSpeed now;
            try { now = Responder.Instance.HudModel.CurrentGameSpeed; }
            catch { return; }
            if (!sSpeedKnown) { sSpeedKnown = true; sSpeed = now; return; }
            if (now == sSpeed) return;
            sSpeed = now;
            Bootstrap.Say(SpeedWords(now));
        }

        private static string SpeedWords(Gameflow.GameSpeed speed)
        {
            switch (speed)
            {
                case Gameflow.GameSpeed.Pause: return "Paused.";
                case Gameflow.GameSpeed.Normal: return "Normal speed.";
                case Gameflow.GameSpeed.Double: return "Fast.";
                case Gameflow.GameSpeed.Triple: return "Fastest.";
                case Gameflow.GameSpeed.Skip: return "Skipping ahead.";
            }
            return Words.Spaced(speed.ToString()) + ".";
        }

        // ---------------------------------------------------------------- doing

        /// <summary>
        /// Say the Sim's current action when it changes. Compared by the words
        /// as well as the instance: the game often replaces one interaction with
        /// a continuation of the same thing, and hearing "Sit" again every few
        /// seconds is noise, not news.
        /// </summary>
        private static void AnnounceAction(Sim sim)
        {
            InteractionInstance now = null;
            try { now = sim.CurrentInteraction; } catch { }
            if (now == sLast) return;
            sLast = now;

            if (now == null)
            {
                // Idle. Nothing is said, but the next action is news even if it
                // is the same kind as the last one.
                sLastSaid = null;
                return;
            }

            string said = Describe(now, sim);
            if (string.IsNullOrEmpty(said) || said == sLastSaid) return;
            sLastSaid = said;
            Bootstrap.Log("sim is now: " + said);
            Bootstrap.Say(said);
        }

        /// <summary>
        /// "Sit, Dining Chair". The name is what the game's own action queue
        /// shows; the target is added because "Sit" alone does not say where,
        /// and "Chat" alone does not say with whom.
        /// </summary>
        private static string Describe(InteractionInstance inst, Sim sim)
        {
            string name = null;
            try { name = Words.Clean(inst.GetInteractionNameForUI()); } catch { }
            if (string.IsNullOrEmpty(name))
            {
                try
                {
                    InteractionObjectPair iop = inst.InteractionObjectPair;
                    name = Words.Clean(iop.InteractionDefinition
                        .GetInteractionName(sim, iop.Target, iop));
                }
                catch
                {
                }
            }
            if (string.IsNullOrEmpty(name)) return null;

            string target = null;
            try
            {
                IGameObject t = inst.Target;
                if (t != null && t != sim)
                {
                    Sim other = t as Sim;
                    if (other != null) target = Words.Clean(other.Name);
                    else
                    {
                        GameObject obj = t as GameObject;
                        if (obj != null) target = Words.Clean(obj.GetLocalizedName());
                    }
                }
            }
            catch
            {
            }

            // Many names already mention the target ("Chat with Gabi"); do not
            // say it twice.
            if (!string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(name) &&
                name.IndexOf(target, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return name + ", " + target;
            }
            return name;
        }

        // --------------------------------------------------------------- camera

        /// <summary>
        /// Turn camera follow on or off. This is the game's own object-follow
        /// camera (CameraController.EnableObjectFollow), not something built on
        /// top of it - Sims 3 has no first-person mode, but it does have this.
        /// </summary>
        public static void ToggleFollow()
        {
            if (sFollowing)
            {
                sFollowing = false;
                sFollowed = null;
                try { CameraController.DisableObjectFollow(); }
                catch (Exception ex) { Bootstrap.Log("follow off failed: " + ex.Message); }
                Bootstrap.Say("Camera follow off.");
                return;
            }

            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null)
            {
                Bootstrap.Say("There is no Sim to follow here.");
                return;
            }
            sFollowing = true;
            sFollowWarned = false;
            if (Follow(sim))
            {
                string name = "your Sim";
                try { name = Words.Clean(sim.Name); } catch { }
                Bootstrap.Say("Camera following " + name + ".");
            }
            else
            {
                sFollowing = false;
                Bootstrap.Say("Could not make the camera follow.");
            }
        }

        /// <summary>
        /// Stay locked on. Switching Sims moves the follow to the new one, and
        /// anything that knocks the camera loose - the game re-centring on a
        /// lot, a mode change - gets the lock put back.
        /// </summary>
        private static void KeepFollowing(Sim sim)
        {
            ulong want = 0;
            try { want = sim.ObjectId.Value; } catch { return; }

            ulong have = 0;
            try { have = CameraController.GetObjectFollowId(); } catch { }

            if (sim == sFollowed && have == want) return;
            if (!Follow(sim) && !sFollowWarned)
            {
                sFollowWarned = true;
                Bootstrap.Log("follow could not be restored");
            }
        }

        private static bool Follow(Sim sim)
        {
            try
            {
                CameraController.EnableObjectFollow(sim.ObjectId.Value, Vector3.Zero);
                sFollowed = sim;
                return true;
            }
            catch (Exception ex)
            {
                Bootstrap.Log("follow failed: " + ex.Message);
                return false;
            }
        }
    }
}
