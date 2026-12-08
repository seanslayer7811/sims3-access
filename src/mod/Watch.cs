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

        private static DateTime sNoSimSince = DateTime.MaxValue;
        private static DateTime sLastSelectTry = DateTime.MinValue;
        private static int sSelectTries;

        /// <summary>
        /// Nobody selected (a new household just moved in): select our Sim, as
        /// clicking their portrait does - a few tries, ten seconds apart, so a
        /// game that is not ready yet is not pestered every frame.
        /// </summary>
        private static void SelectIfNobodyIs(Sim sim)
        {
            Sim selected = null;
            try { selected = Sims3.Gameplay.Core.PlumbBob.SelectedActor; } catch { }
            if (selected != null) { sSelectTries = 0; return; }
            if (sSelectTries >= 3 || (DateTime.Now - sLastSelectTry).TotalSeconds < 10) return;
            bool live = false;
            try { live = Sims3.Gameplay.GameStates.IsLiveState; } catch { }
            if (!live) return;
            sLastSelectTry = DateTime.Now;
            sSelectTries++;
            bool ok = false;
            try { ok = Sims3.Gameplay.Core.PlumbBob.SelectActor(sim); } catch (Exception ex) { Bootstrap.Log("auto select failed: " + ex.Message); }
            Bootstrap.Log("nobody selected; selecting " + Words.Clean(sim.Name) + " -> " + ok);
        }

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
            try { Alerts.Tick(); }
            catch (Exception ex) { Bootstrap.Log("alerts failed: " + ex.Message); }

            Sim sim = null;
            try { sim = Who.Active(); } catch { }
            if (sim == null)
            {
                // Live mode for a while and still nobody: say so, and log why.
                if (sNoSimSince == DateTime.MaxValue) sNoSimSince = DateTime.Now;
                else if ((DateTime.Now - sNoSimSince).TotalSeconds > 15) { try { Who.DiagnoseMissing(); } catch { } }
                return;
            }
            sNoSimSince = DateTime.MaxValue;
            SelectIfNobodyIs(sim);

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
            if (Alerts.Speed) Bootstrap.Say(SpeedWords(now));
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
        private static Sim sLastSim;
        private static DateTime sIdleSince = DateTime.MaxValue;
        private static bool sIdleSaid;

        private static void AnnounceAction(Sim sim)
        {
            // Only the Sim you control. Switching Sims starts afresh, so the
            // new Sim's current action is said.
            if (!ReferenceEquals(sim, sLastSim))
            {
                sLastSim = sim;
                sLast = null;
                sLastSaid = null;
                sIdleSaid = true;      // do not call a Sim idle just for being switched to
            }
            InteractionInstance now = null;
            try { now = sim.CurrentInteraction; } catch { }

            if (now == null)
            {
                if (sLast != null) { sLast = null; sIdleSince = DateTime.Now; sIdleSaid = false; }
                // Idle for a few seconds with nothing waiting: say so once, as
                // the empty queue in the corner shows a sighted player.
                int queued = 0;
                try { queued = sim.InteractionQueue.Count; } catch { }
                if (!sIdleSaid && queued == 0 && (DateTime.Now - sIdleSince).TotalSeconds > 3)
                {
                    sIdleSaid = true;
                    sLastSaid = null;      // the next action is news even if the same kind
                    if (Alerts.Doing) Bootstrap.Say(Words.Clean(sim.FirstName) + " is free, with nothing to do.");
                }
                return;
            }
            if (now == sLast) return;
            sLast = now;
            sIdleSaid = true;

            string said = Describe(now, sim);
            if (string.IsNullOrEmpty(said) || said == sLastSaid) return;
            sLastSaid = said;
            Bootstrap.Log("sim is now: " + said);
            if (Alerts.Doing) Bootstrap.Say(said);
        }

        /// <summary>The game's placeholder for an untranslated name ("Career Data Not Loaded").</summary>
        private static bool Placeholder(string name)
        {
            return string.IsNullOrEmpty(name) || name.IndexOf("Not Loaded", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.StartsWith("*") || name.StartsWith("Gameplay/");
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
            // "Idle" is the game's name for standing about: not news.
            if (name == "Idle") return null;
            if (Placeholder(name))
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
            // Still a placeholder: at work, the job's own name says it.
            if (Placeholder(name))
            {
                try
                {
                    string job = sim.CareerManager.Occupation == null ? null : Words.Clean(sim.CareerManager.Occupation.CareerName);
                    name = Placeholder(job) ? "At work" : "At work, " + job;
                }
                catch
                {
                    name = null;
                }
            }
            if (Placeholder(name)) return null;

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
