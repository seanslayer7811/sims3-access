// Create-a-Sim, built from the game's own model instead of its screen.
//
// WHY THIS EXISTS. Read as a window tree, CAS offers the player things like:
//
//     unlabelled button 0
//     Hairstyles can be set per individual outfit category or for all categories.
//     Freckles 3
//
// which is navigable and meaningless. The screen is thumbnails and icon
// buttons: the words simply are not in it.
//
// The game keeps the whole of CAS as a model - Responder.Instance.CASModel -
// with FirstName, LastName, Gender, Age, Zodiac, favourites and the lifetime
// wish all readable AND settable. So we read the model, say it in plain
// language, and write back to it when the player chooses something. No clicking,
// no hit-testing, no guessing what a picture means.
using System;
using System.Collections.Generic;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Sims3Access
{
    public class CasScreen : IScreen
    {
        public string Name { get { return "Create a Sim"; } }

        private static ICASModel Model()
        {
            try { return Responder.Instance.CASModel; }
            catch { return null; }
        }

        /// <summary>
        /// Only while Create-a-Sim is genuinely on screen.
        ///
        /// This first asked whether CurrentSimDescription was non-null, which
        /// stays true long after CAS closes - so this screen kept claiming the
        /// lot chooser and the lots could not be selected at all. The CAS
        /// windows being present is the thing that is actually true.
        /// </summary>
        public bool Applies()
        {
            bool on = Model() != null &&
                      (MenuReader.ScreenHasWindow("CASCharacterSheet") ||
                       MenuReader.ScreenHasWindow("CASPuck") ||
                       MenuReader.ScreenHasWindow("CASBasics"));
            if (!on) { sPickingWish = false; sChoosing = CasField.None; }   // never carried into the next visit
            return on;
        }

        public List<Item> Build()
        {
            List<Item> items = new List<Item>();
            ICASModel m = Model();
            if (m == null) return items;

            sRawChoice.Clear();      // refilled from the game's buttons as they are merged

            // The lifetime-wish sub-list replaces the screen while it is open.
            if (sPickingWish) return BuildWishList(m);
            // So do the gender and age lists.
            if (sChoosing != CasField.None) return BuildChoiceList(m);

            // A guide first: the screen as steps, top to bottom, the way Sims 4
            // Access's guided Create a Sim walks through it.
            Item guide = new Item();
            guide.Kind = "Info";
            guide.Group = GroupStart;
            guide.Text = "Create a Sim in 6 steps: name, gender and age, traits, lifetime wish, voice, then finish. " +
                         "Down goes through them; Left and Right jump a whole step. Or use Quick create, next, for all of it at once";
            items.Add(guide);

            // Quick create, as Sims 4 Access's guided creation lets you skip:
            // a random name, traits and lifetime wish in one press.
            Item quick = new Item();
            quick.Kind = "CasQuick";
            quick.Group = GroupStart;
            quick.Text = "Quick create: a random name, traits and lifetime wish. Then go to step 6 and Accept";
            items.Add(quick);

            // Identity, in the order a person would fill it in.
            Field(items, "First name", Safe(m.FirstName), GroupName, CasField.FirstName);
            Field(items, "Last name", Safe(m.LastName), GroupName, CasField.LastName);
            Field(items, "Household name", Safe(m.HouseholdName), GroupName, CasField.HouseholdName);

            Choice(items, "Gender", GenderWord(m) + ". Enter to choose", GroupBasics, CasField.Gender);
            Choice(items, "Age", AgeWord(m) + ". Enter to choose", GroupBasics, CasField.Age);

            // Traits: the thing that actually defines a Sim, and the thing the
            // picture-based UI made hardest to get right.
            AddTraits(items, m);

            Item wish = new Item();
            wish.Kind = "CasWish";
            wish.Group = GroupWish;
            wish.Text = "Lifetime wish, " + WishWord(m) + ". Enter to choose";
            items.Add(wish);

            AddVoice(items, m);

            // A household of several Sims: who is in it, and which one the rest
            // of this screen is editing. The game shows this as a row of
            // portraits; Enter on a name edits that Sim instead.
            AddHousehold(items, m);

            return items;
        }

        // The steps, as group names: Left and Right jump between them.
        public const string GroupStart = "Start";
        public const string GroupName = "Step 1, name";
        public const string GroupBasics = "Step 2, gender and age";
        public const string GroupTraits = "Step 3, traits";
        public const string GroupWish = "Step 4, lifetime wish";
        public const string GroupVoice = "Step 5, voice";
        public const string GroupHousehold = "Household";
        public const string GroupFinish = "Step 6, finish";
        public const string GroupLooks = "Looks and clothes, the game's own buttons";
        public const string GroupOther = "Other game buttons";

        private static readonly string[] kStepOrder = { GroupStart, GroupName, GroupBasics, GroupTraits, GroupWish, GroupVoice,
                                                        GroupHousehold, GroupFinish, GroupLooks, GroupOther };

        /// <summary>
        /// Where one of the game's own Create-a-Sim buttons goes, or null to
        /// leave it out: the gender and age buttons repeat step 2, and the
        /// camera's zoom and rotate mean nothing without the picture.
        /// </summary>
        public static string RawGroup(Item ui)
        {
            string t = (ui.Text ?? "").Trim();
            int comma = t.IndexOf(',');
            if (comma > 0) t = t.Substring(0, comma);
            switch (t)
            {
                case "Accept":
                case "Add a Sim or Pet":
                case "Pre-made Sims":
                case "Cancel and Exit":
                    return GroupFinish;
                case "Randomize Name":
                    return GroupName;
                case "Male": case "Female":
                case "Baby": case "Toddler": case "Child": case "Teen":
                case "Young Adult": case "Adult": case "Elder":
                    // Step 2's lists press these; they are not listed twice.
                    RememberChoiceButton(t, ui);
                    return null;
                case "Zoom In": case "Zoom Out": case "Rotate Left": case "Rotate Right":
                    return null;
                case "Basics": case "Hair": case "Looks": case "Clothing": case "Personality":
                case "Randomize": case "Skin Tone":
                    return GroupLooks;
            }
            if (ui.Slider != null) return GroupLooks;
            if ((ui.Group ?? "").StartsWith("Supernatural")) return GroupLooks;
            return GroupOther;
        }

        /// <summary>Put the whole list in step order; Accept first in the finish step.</summary>
        public static List<Item> Order(List<Item> merged)
        {
            List<Item> ordered = new List<Item>();
            foreach (string step in kStepOrder)
            {
                List<Item> part = merged.FindAll(delegate(Item it) { return it.Group == step; });
                if (step == GroupFinish)
                {
                    part.Sort(delegate(Item a, Item b)
                    {
                        bool aa = (a.Text ?? "").StartsWith("Accept"), bb = (b.Text ?? "").StartsWith("Accept");
                        return bb.CompareTo(aa);
                    });
                }
                ordered.AddRange(part);
            }
            // Anything in a group not named above stays, at the end.
            foreach (Item it in merged) if (!ordered.Contains(it)) ordered.Add(it);
            return ordered;
        }

        // ------------------------------------------------------ quick create

        private static bool sQuickRunning;

        /// <summary>
        /// A random name, a full set of random traits (the game's own
        /// RandomizeName and RandomizeTraits, as the Name dialog's Randomize
        /// buttons use), then a random lifetime wish from those the new traits
        /// offer. Gender, age and looks are left as they are.
        /// </summary>
        public static void QuickCreate()
        {
            if (sQuickRunning) return;
            sQuickRunning = true;
            Bootstrap.Say("Quick create.");
            ICASModel m = Model();
            if (m == null) { Bootstrap.Say("Create a Sim is not ready yet. Try again in a moment."); sQuickRunning = false; return; }
            string before;
            try
            {
                m.RandomizeName();
                try
                {
                    CASController.Singleton.OnSimFirstNameChanged(m.FirstName, m.LastName, m.Age, m.Gender, m.Zodiac.ToString());
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(m.HouseholdName)) m.HouseholdName = m.LastName;
                before = TraitKey(m);
                m.RandomizeTraits();
            }
            catch (Exception ex)
            {
                Bootstrap.Log("quick create failed: " + ex);
                Bootstrap.Say("Quick create did not finish.");
                sQuickRunning = false;
                return;
            }
            // The traits arrive a moment later; wait (by the reader's frame
            // tick, not Simulator.Sleep, which stalls while the game is paused)
            // until the set has changed and is not empty, up to ~3 s. A Sim
            // that already had traits would otherwise be read with the old
            // ones, and the wish picked from what the old traits offered.
            WaitForTraits(m, before, 0);
        }

        private static void WaitForTraits(ICASModel m, string before, int tries)
        {
            Later.After(50, delegate
            {
                string now = TraitKey(m);
                if ((now.Length == 0 || now == before) && tries < 60) { WaitForTraits(m, before, tries + 1); return; }
                FinishQuickCreate(m);
            });
        }

        private static void FinishQuickCreate(ICASModel m)
        {
            try
            {
                string wishName = "none offered";
                List<IInitialMajorWish> wishes = null;
                try { wishes = m.GetLifetimeWishes(); } catch { }
                if (wishes != null && wishes.Count > 0)
                {
                    IInitialMajorWish w = wishes[new Random().Next(wishes.Count)];
                    m.LifetimeWish = w.PrimitiveId;
                    try { m.CurrentSimDescription.SimLifetimeWish = w.PrimitiveId; } catch { }
                    wishName = Words.Clean(w.GetMajorWishName(m.CurrentSimDescription));
                }
                List<string> traits = new List<string>();
                foreach (ITraitEntryInfo t in m.GetCurrentTraits())
                {
                    string n = Words.Clean(Responder.Instance.LocalizationModel.LocalizeString(
                        m.Gender == CASAgeGenderFlags.Female, t.TraitNameInfo));
                    if (!string.IsNullOrEmpty(n)) traits.Add(n);
                }
                Bootstrap.Log("CAS quick create: " + m.FirstName + " " + m.LastName);
                Bootstrap.Say(Words.Clean(m.FirstName) + " " + Words.Clean(m.LastName) + ". Traits: " +
                              (traits.Count == 0 ? "none yet" : string.Join(", ", traits.ToArray())) +
                              ". Lifetime wish: " + wishName + ". Change anything you like, then Accept.");
                MenuReader.RefreshSoon();
            }
            catch (Exception ex)
            {
                Bootstrap.Log("quick create failed: " + ex);
                Bootstrap.Say("Quick create did not finish.");
            }
            finally
            {
                sQuickRunning = false;
            }
        }

        /// <summary>The current traits as one comparable string ("" for none).</summary>
        private static string TraitKey(ICASModel m)
        {
            try
            {
                List<string> ids = new List<string>();
                foreach (ITraitEntryInfo t in m.GetCurrentTraits()) ids.Add(t.TraitGuid.ToString());
                ids.Sort();
                return string.Join(",", ids.ToArray());
            }
            catch
            {
                return "";
            }
        }

        // ------------------------------------------------------------ wishes
        // Enter on "Lifetime wish" opens the game's offered wishes as a list
        // (this screen's own sub-list, like a pie menu's): Up and Down move,
        // Space reads what the wish asks for, Enter picks it, Backspace goes
        // back. Cycling one at a time with Enter made five long descriptions
        // the only way to hear what was on offer.
        private static bool sPickingWish;

        public static bool PickingWish { get { return sPickingWish; } }

        /// <summary>A sub-list (lifetime wishes, gender or age) is open over the screen.</summary>
        public static bool Picking { get { return sPickingWish || sChoosing != CasField.None; } }

        // ------------------------------------------------- gender and age lists
        // Enter on Gender or Age opens a short list, Up and Down move, Enter
        // picks, Escape goes back unchanged. Picking presses the game's own
        // Male / Female / age button - the same thing a click does, outfits
        // and all - and only falls back to the model when the button is gone.
        private static CasField sChoosing = CasField.None;
        private static readonly Dictionary<string, Sims3.UI.WindowBase> sRawChoice = new Dictionary<string, Sims3.UI.WindowBase>();

        private static readonly string[] kAgeLabels = { "Toddler", "Child", "Teen", "Young adult", "Adult", "Elder" };
        private static readonly string[] kAgeButtons = { "Toddler", "Child", "Teen", "Young Adult", "Adult", "Elder" };
        private static readonly CASAgeGenderFlags[] kAges = { CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Child, CASAgeGenderFlags.Teen,
                                                               CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Elder };

        public static CasField Choosing { get { return sChoosing; } }

        public static void OpenChoiceList(CasField field)
        {
            if (field != CasField.Gender && field != CasField.Age) return;
            sChoosing = field;
            Bootstrap.Log("CAS " + field + " list opened");
        }

        /// <summary>Escape out of the gender or age list. True if one was open.</summary>
        public static bool CloseChoiceList()
        {
            if (sChoosing == CasField.None) return false;
            Bootstrap.Say((sChoosing == CasField.Gender ? "Gender" : "Age") + " unchanged.");
            sChoosing = CasField.None;
            return true;
        }

        private static List<Item> BuildChoiceList(ICASModel m)
        {
            List<Item> items = new List<Item>();
            string group = sChoosing == CasField.Gender ? "Gender" : "Age";
            if (sChoosing == CasField.Gender)
            {
                bool male = false;
                try { male = m.Gender == CASAgeGenderFlags.Male; } catch { }
                items.Add(ChoiceItem(group, "Male", "Male", male));
                items.Add(ChoiceItem(group, "Female", "Female", !male));
            }
            else
            {
                CASAgeGenderFlags age = 0;
                try { age = m.Age; } catch { }
                for (int i = 0; i < kAges.Length; i++) items.Add(ChoiceItem(group, kAgeLabels[i], kAgeButtons[i], age == kAges[i]));
            }
            return items;
        }

        private static Item ChoiceItem(string group, string label, string button, bool current)
        {
            Item item = new Item();
            item.Kind = "CasChoicePick";
            item.Group = group;
            item.CasField = sChoosing;
            item.Command = button;
            item.Text = label + (current ? ", current" : "");
            return item;
        }

        /// <summary>Called for each of the game's CAS buttons as the screen is read: remember gender and age buttons.</summary>
        private static void RememberChoiceButton(string caption, Item ui)
        {
            Sims3.UI.WindowBase w = ui.Target ?? ui.Window;
            if (w != null && !sRawChoice.ContainsKey(caption)) sRawChoice[caption] = w;
        }

        /// <summary>Enter on a gender or age: press the game's button for it.</summary>
        public static void PickChoice(Item item)
        {
            ICASModel m = Model();
            CasField field = item.CasField;
            sChoosing = CasField.None;
            string label = item.Text;
            if (label.EndsWith(", current")) { Bootstrap.Say(label.Substring(0, label.Length - 9) + ", unchanged."); return; }
            try
            {
                Sims3.UI.WindowBase w;
                Sims3.UI.Button b = sRawChoice.TryGetValue(item.Command ?? "", out w) ? w as Sims3.UI.Button : null;
                if (b != null)
                {
                    bool enabled = true;
                    try { enabled = b.Enabled; } catch { }
                    if (!enabled) { Bootstrap.Say(label + " is not available for this Sim."); return; }
                    if (MenuReader.ClickGameButton(b))
                    {
                        Bootstrap.Log("CAS " + field + " -> " + label + " (game button)");
                        Bootstrap.Say(label + ".");
                        return;
                    }
                }
                // No button to press: set the model, as before.
                if (m == null) return;
                if (field == CasField.Gender) m.Gender = label == "Male" ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
                else
                {
                    int i = Array.IndexOf(kAgeLabels, label);
                    if (i >= 0) m.Age = kAges[i];
                }
                Bootstrap.Log("CAS " + field + " -> " + label + " (model)");
                Bootstrap.Say(label + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("CAS choice failed: " + ex.Message);
                Bootstrap.Say("Could not change that.");
            }
        }

        public static void OpenWishList()
        {
            ICASModel m = Model();
            if (m == null) return;
            try
            {
                if (m.GetCurrentTraits().Count == 0)
                {
                    Bootstrap.Say("Choose traits first. The lifetime wishes on offer depend on them.");
                    return;
                }
            }
            catch
            {
            }
            sPickingWish = true;
            Bootstrap.Log("CAS wish list opened");
        }

        /// <summary>Backspace out of the wish list. True if it was open.</summary>
        public static bool CloseWishList()
        {
            if (!sPickingWish) return false;
            sPickingWish = false;
            Bootstrap.Say("Lifetime wish unchanged.");
            return true;
        }

        private static List<Item> BuildWishList(ICASModel m)
        {
            List<Item> items = new List<Item>();
            List<IInitialMajorWish> wishes = null;
            try { wishes = m.GetLifetimeWishes(); } catch { }
            uint current = CurrentWish(m);
            ISimDescription sim = null;
            try { sim = m.CurrentSimDescription; } catch { }
            if (wishes != null)
            {
                foreach (IInitialMajorWish w in wishes)
                {
                    string name = null;
                    try { name = Words.Clean(w.GetMajorWishName(sim)); } catch { }
                    if (string.IsNullOrEmpty(name)) continue;
                    Item item = new Item();
                    item.Kind = "CasWishPick";
                    item.Group = "Lifetime wishes";
                    item.Wish = w;
                    item.Text = name + (w.PrimitiveId == current ? ", chosen" : "");
                    items.Add(item);
                }
            }
            if (items.Count == 0)
            {
                Info(items, "No lifetime wishes are offered for this Sim", "Lifetime wishes");
            }
            return items;
        }

        public static void PickWish(Item item)
        {
            ICASModel m = Model();
            if (m == null || item.Wish == null) return;
            try
            {
                m.LifetimeWish = item.Wish.PrimitiveId;
                try
                {
                    ISimDescription sim = m.CurrentSimDescription;
                    if (sim != null) sim.SimLifetimeWish = item.Wish.PrimitiveId;
                }
                catch
                {
                }
                sPickingWish = false;
                string name = item.Text;
                if (name.EndsWith(", chosen")) name = name.Substring(0, name.Length - 8);
                Bootstrap.Log("CAS lifetime wish: " + name);
                Bootstrap.Say("Lifetime wish, " + name + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("lifetime wish failed: " + ex.Message);
                Bootstrap.Say("Could not set the lifetime wish.");
            }
        }

        public static void DescribeWish(Item item)
        {
            try
            {
                ISimDescription sim = Model().CurrentSimDescription;
                string about = Words.Clean(item.Wish.GetMajorWishDescription(sim));
                string needs = null;
                try { needs = Words.Clean(CASCharacter.GetLifetimeWishBullets(item.Wish, sim)); } catch { }
                Bootstrap.Say((string.IsNullOrEmpty(about) ? "No description." : about) +
                              (string.IsNullOrEmpty(needs) ? "" : " To complete it: " + needs));
            }
            catch
            {
                Bootstrap.Say("No description.");
            }
        }

        // ------------------------------------------------------------- voice
        private static void AddVoice(List<Item> items, ICASModel m)
        {
            int count = 0;
            try { count = CASCharacter.GetNumVoiceTypes(m.Age); } catch { }
            if (count <= 0) return;
            int voice = 0;
            float pitch = 0.5f;
            try { voice = (int)m.VoiceVariation; } catch { }
            try { pitch = m.VoicePitchModifier; } catch { }

            Item v = new Item();
            v.Kind = "CasVoice";
            v.Group = GroupVoice;
            v.Text = "Voice " + (voice + 1) + " of " + count + ". Enter or Left and Right to change, plays a sample";
            items.Add(v);

            Item p = new Item();
            p.Kind = "CasPitch";
            p.Group = GroupVoice;
            p.Text = "Voice pitch, " + (int)Math.Round(pitch * 100) + " percent. Left and right to adjust";
            items.Add(p);
        }

        /// <summary>Next or previous voice, as the voice buttons do, then a sample.</summary>
        public static void StepVoice(int direction)
        {
            ICASModel m = Model();
            if (m == null) return;
            try
            {
                int count = CASCharacter.GetNumVoiceTypes(m.Age);
                if (count <= 1) { Bootstrap.Say("Only one voice at this age."); return; }
                int now = (int)m.VoiceVariation;
                int next = ((now + direction) % count + count) % count;
                m.RequestSetVoiceVariation(m.VoiceVariation);      // for Undo, as the game does
                m.VoiceVariation = (VoiceVariationType)next;
                PlaySample(m);
                Bootstrap.Log("CAS voice " + (next + 1));
                Bootstrap.Say("Voice " + (next + 1) + " of " + count + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("voice change failed: " + ex.Message);
                Bootstrap.Say("Could not change the voice.");
            }
        }

        /// <summary>Pitch up or down by a tenth, as the pitch slider does, then a sample.</summary>
        public static void StepPitch(int direction)
        {
            ICASModel m = Model();
            if (m == null) return;
            try
            {
                float old = m.VoicePitchModifier;
                float now = (float)Math.Round(old + direction * 0.1f, 1);
                if (now < 0f) now = 0f;
                if (now > 1f) now = 1f;
                m.RequestSetPitch(old);                            // for Undo, as the slider does
                m.VoicePitchModifier = now;
                PlaySample(m);
                Bootstrap.Log("CAS pitch " + now);
                Bootstrap.Say("Voice pitch, " + (int)Math.Round(now * 100) + " percent.");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("pitch change failed: " + ex.Message);
                Bootstrap.Say("Could not change the pitch.");
            }
        }

        private static uint sSample;

        /// <summary>
        /// The same sample CASCharacter.PlayVoicePreview plays: the voice clip
        /// for this age, gender and voice, at this pitch.
        /// </summary>
        private static void PlaySample(ICASModel m)
        {
            try
            {
                string name = "vo_cas_playera";
                CASAgeGenderFlags age = m.Age & CASAgeGenderFlags.AgeMask;
                switch (age)
                {
                    case CASAgeGenderFlags.Baby: name += "_b"; break;
                    case CASAgeGenderFlags.Toddler: name += "_p"; break;
                    case CASAgeGenderFlags.Child: name += "_c"; break;
                    default: name += (m.Gender == CASAgeGenderFlags.Male) ? "_m" : "_f"; break;
                }
                name += (char)(97 + (int)m.VoiceVariation);
                float ageVal = 4f;
                switch (age)
                {
                    case CASAgeGenderFlags.Baby: ageVal = 0f; break;
                    case CASAgeGenderFlags.Toddler: ageVal = 1f; break;
                    case CASAgeGenderFlags.Child: ageVal = 2f; break;
                    case CASAgeGenderFlags.Teen: ageVal = 3f; break;
                    case CASAgeGenderFlags.Adult: ageVal = 5f; break;
                    case CASAgeGenderFlags.Elder: ageVal = 6f; break;
                }
                if (sSample != 0) Sims3.SimIFace.Audio.StopSound(sSample);
                sSample = Sims3.SimIFace.Audio.CreateSound(name);
                Sims3.SimIFace.Audio.SetSoundProperty(sSample, 1218197346u, ageVal);
                Sims3.SimIFace.Audio.SetSoundProperty(sSample, 2006605812u, m.VoicePitchModifier);
                Sims3.SimIFace.Audio.StartSoundById(sSample);
            }
            catch (Exception ex)
            {
                Bootstrap.Log("voice sample failed: " + ex.Message);
            }
        }

        private static void AddHousehold(List<Item> items, ICASModel m)
        {
            try
            {
                List<ISimDescription> sims = m.GetSimsInHousehold();
                if (sims == null || sims.Count < 2) return;
                int editing = m.PreviewSimIndex;
                for (int i = 0; i < sims.Count; i++)
                {
                    ISimDescription sim = sims[i];
                    string name = null, age = null;
                    try { name = Words.Clean(sim.FullName); } catch { }
                    try { age = Words.Clean(sim.AgeLocalizedText); } catch { }
                    if (string.IsNullOrEmpty(name)) name = "Sim " + (i + 1) + ", no name yet";
                    Item item = new Item();
                    item.Kind = "HouseholdSim";
                    item.Group = GroupHousehold;
                    item.HouseholdIndex = i;
                    item.Text = name + (string.IsNullOrEmpty(age) ? "" : ", " + age) +
                                (i == editing ? ", editing now" : "");
                    items.Add(item);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("household read failed: " + ex.Message);
            }
        }

        /// <summary>Edit another household member, as clicking their portrait does.</summary>
        public static void EditHouseholdSim(Item item)
        {
            try
            {
                ICASModel m = Model();
                if (m == null || item.HouseholdIndex < 0) return;
                if (m.PreviewSimIndex == item.HouseholdIndex)
                {
                    Bootstrap.Say("Already editing this Sim.");
                    return;
                }
                m.RequestSetPreviewSim(item.HouseholdIndex);
                string name = item.Text;
                int comma = name.IndexOf(", ");
                if (comma > 0) name = name.Substring(0, comma);
                Bootstrap.Log("CAS editing household sim " + item.HouseholdIndex);
                Bootstrap.Say("Editing " + name + ".");
            }
            catch (Exception ex)
            {
                Bootstrap.Log("household switch failed: " + ex.Message);
                Bootstrap.Say("Could not switch to that Sim.");
            }
        }

        /// <summary>
        /// The lifetime wish of the Sim being edited, read from the Sim itself:
        /// ICASModel.LifetimeWish did not read back what was just set, so the
        /// item said "not chosen" and every Enter started again at 1 of 5.
        /// </summary>
        private static uint CurrentWish(ICASModel m)
        {
            try
            {
                ISimDescription sim = m.CurrentSimDescription;
                if (sim != null && sim.SimLifetimeWish != 0) return sim.SimLifetimeWish;
            }
            catch
            {
            }
            try { return m.LifetimeWish; } catch { return 0; }
        }

        /// <summary>
        /// Open the game's own trait picker, exactly as the "Add Traits" button
        /// in CASRequiredItemsDialog does (ShowTraitsDialogTask): the traits
        /// valid for this age and species, the current ones pre-chosen, and
        /// the result handed to RequestSetTraits. The picker is a dialog the
        /// reader already knows how to read and press.
        /// </summary>
        public static void OpenTraitPicker()
        {
            // Two Enters before the task runs would queue two pickers.
            if (sPickerQueued || TraitPickerScreen.IsOpen()) return;
            sPickerQueued = true;
            Bootstrap.Say("Opening traits.");
            Sims3.SimIFace.Simulator.AddObject(new OneShotFunctionTask(TraitPickerTask));
        }

        private static bool sPickerQueued;

        private static void TraitPickerTask()
        {
            sPickerQueued = false;
            try
            {
                ICASModel m = Model();
                if (m == null) return;
                Dictionary<ulong, ITraitEntryInfo> current = new Dictionary<ulong, ITraitEntryInfo>();
                foreach (ITraitEntryInfo t in m.GetCurrentTraits()) current[t.TraitGuid] = t;
                CASAGSAvailabilityFlags ageSpecies =
                    CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(m.Age | m.Species);
                List<ITraitEntryInfo> possible = new List<ITraitEntryInfo>();
                foreach (ITraitEntryInfo t in m.GetDictionaryTraits())
                {
                    if (t.TraitValidForAgeSpecies(ageSpecies)) possible.Add(t);
                }
                List<ulong> chosen = TraitsPickerDialog.Show(m.CurrentSimDescription, m.MaxTraits,
                    current, possible, null, true, true, true, true);
                if (chosen != null)
                {
                    m.RequestSetTraits(chosen, false);
                    Bootstrap.Log("CAS traits set: " + chosen.Count);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait picker failed: " + ex);
                Bootstrap.Say("Could not open the traits.");
            }
        }

        /// <summary>
        /// Step to the next lifetime wish the game offers for these traits, the
        /// way Enter steps Gender and Age. Says its name and what it asks for.
        /// </summary>
        public static void NextWish()
        {
            try
            {
                ICASModel m = Model();
                if (m == null) return;
                if (m.GetCurrentTraits().Count == 0)
                {
                    Bootstrap.Say("Choose traits first. The lifetime wishes on offer depend on them.");
                    return;
                }
                List<IInitialMajorWish> wishes = m.GetLifetimeWishes();
                if (wishes == null || wishes.Count == 0)
                {
                    Bootstrap.Say("No lifetime wishes are offered for this Sim.");
                    return;
                }
                uint current = CurrentWish(m);
                int at = -1;
                for (int i = 0; i < wishes.Count; i++)
                {
                    if (wishes[i].PrimitiveId == current) { at = i; break; }
                }
                IInitialMajorWish next = wishes[(at + 1) % wishes.Count];
                m.LifetimeWish = next.PrimitiveId;
                // Onto the Sim as well, which is what Accept checks.
                try
                {
                    ISimDescription simNow = m.CurrentSimDescription;
                    if (simNow != null) simNow.SimLifetimeWish = next.PrimitiveId;
                }
                catch
                {
                }
                ISimDescription sim = m.CurrentSimDescription;
                string name = Words.Clean(next.GetMajorWishName(sim));
                string about = Words.Clean(next.GetMajorWishDescription(sim));
                Bootstrap.Log("CAS lifetime wish: " + name);
                Bootstrap.Say(name + ", " + ((at + 1) % wishes.Count + 1) + " of " + wishes.Count +
                              (string.IsNullOrEmpty(about) ? "." : ". " + about));
            }
            catch (Exception ex)
            {
                Bootstrap.Log("lifetime wish failed: " + ex.Message);
                Bootstrap.Say("Could not change the lifetime wish.");
            }
        }

        private static void AddTraits(List<Item> items, ICASModel m)
        {
            int max = 5;
            try { max = m.MaxTraits; } catch { }

            // From the CAS model, as the game's own trait icons are: the old
            // read went through SimDescription.TraitManager.List, which does
            // not exist, so five chosen traits still read "No traits chosen".
            List<string> chosen = new List<string>();
            try
            {
                foreach (ITraitEntryInfo t in m.GetCurrentTraits())
                {
                    string n = Words.Clean(Responder.Instance.LocalizationModel.LocalizeString(
                        m.Gender == CASAgeGenderFlags.Female, t.TraitNameInfo));
                    if (!string.IsNullOrEmpty(n)) chosen.Add(n);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("could not read traits: " + ex.Message);
            }

            // ONE line, however many traits: once chosen they are a summary,
            // not five stops on the way down the list. Enter opens the picker.
            if (chosen.Count == 0)
            {
                Traits(items, "Traits, none chosen yet, you may pick " + max + ". Enter to choose");
            }
            else
            {
                Traits(items, "Traits, " + string.Join(", ", chosen.ToArray()) +
                       (chosen.Count < max ? ", " + (max - chosen.Count) + " more allowed" : "") +
                       ". Enter to change");
            }
        }

        private static void Traits(List<Item> items, string text)
        {
            Item item = new Item();
            item.Text = text;
            item.Kind = "CasTraits";
            item.Group = GroupTraits;
            items.Add(item);
        }

        /// <summary>The Sim's traits, by name, however the build exposes them.</summary>
        private static List<object> TraitNamesOf(ISimDescription sim)
        {
            List<object> names = new List<object>();
            try
            {
                object tm = sim.GetType()
                    .GetProperty("TraitManager").GetValue(sim, null);
                if (tm == null) return names;
                System.Collections.IEnumerable list =
                    tm.GetType().GetProperty("List") != null
                        ? tm.GetType().GetProperty("List")
                            .GetValue(tm, null) as System.Collections.IEnumerable
                        : null;
                if (list == null) return names;
                foreach (object trait in list)
                {
                    if (trait == null) continue;
                    System.Reflection.FieldInfo f = trait.GetType().GetField(
                        "mTraitName",
                        System.Reflection.BindingFlags.Public |
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance);
                    string n = (f == null)
                        ? null : Words.Clean(Convert.ToString(f.GetValue(trait)));
                    if (!string.IsNullOrEmpty(n)) names.Add(n);
                }
            }
            catch (Exception ex)
            {
                Bootstrap.Log("trait list failed: " + ex.Message);
            }
            return names;
        }

        private static string Safe(string s)
        {
            s = Words.Clean(s);
            return string.IsNullOrEmpty(s) ? "not set" : s;
        }

        private static string GenderWord(ICASModel m)
        {
            try
            {
                return (m.Gender == CASAgeGenderFlags.Male) ? "Male" : "Female";
            }
            catch { return "unknown"; }
        }

        private static string AgeWord(ICASModel m)
        {
            try
            {
                switch (m.Age)
                {
                    case CASAgeGenderFlags.Baby: return "Baby";
                    case CASAgeGenderFlags.Toddler: return "Toddler";
                    case CASAgeGenderFlags.Child: return "Child";
                    case CASAgeGenderFlags.Teen: return "Teen";
                    case CASAgeGenderFlags.YoungAdult: return "Young adult";
                    case CASAgeGenderFlags.Adult: return "Adult";
                    case CASAgeGenderFlags.Elder: return "Elder";
                }
            }
            catch
            {
            }
            return "unknown";
        }

        private static string WishWord(ICASModel m)
        {
            try
            {
                uint wish = CurrentWish(m);
                if (wish == 0) return "not chosen";
                IInitialMajorWish w = m.GetLifetimeWish(wish);
                string name = w == null ? null : Words.Clean(w.GetMajorWishName(m.CurrentSimDescription));
                return string.IsNullOrEmpty(name) ? "chosen" : name;
            }
            catch { return "not chosen"; }
        }

        private static void Field(List<Item> items, string label, string value,
                                 string group, CasField field)
        {
            Item item = new Item();
            item.Text = label + ", " + value;
            item.Kind = "CasField";
            item.Group = group;
            item.CasField = field;
            items.Add(item);
        }

        private static void Choice(List<Item> items, string label, string value,
                                   string group, CasField field)
        {
            Item item = new Item();
            item.Text = label + ", " + value;
            item.Kind = "CasChoice";
            item.Group = group;
            item.CasField = field;
            items.Add(item);
        }

        private static void Info(List<Item> items, string text, string group)
        {
            Item item = new Item();
            item.Text = text;
            item.Kind = "Info";
            item.Group = group;
            items.Add(item);
        }
    }

    /// <summary>Which part of the CAS model an item edits.</summary>
    public enum CasField
    {
        None = 0,
        FirstName,
        LastName,
        HouseholdName,
        Gender,
        Age
    }
}
