// The Telephone Services list: pizza, repairman, maid, newspaper, adoption,
// fire, police - all of it, not just the one-off calls.
//
// Read raw, a row says only a name and a price, which hides everything that
// decides whether pressing Enter will do anything: a maid you have already
// hired, a repairman already on the way, a service you cannot afford. The row
// controller carries a ServiceInfo with exactly those facts, and
// IServicesModel.CanRequestServiceFromPhone is the same test the dialog runs
// before it places the call - so the mod asks it rather than guessing.
using System;
using System.Reflection;
using Sims3.UI;

namespace Sims3Access
{
    public static class Services
    {
        /// <summary>The ServiceInfo behind a table row, or null if it is not a service row.</summary>
        public static ServiceInfo Info(TableRow row)
        {
            try
            {
                object controller = row == null ? null : row.RowController;
                if (controller == null) return null;
                if (controller.GetType().Name != "ServiceRowController") return null;
                FieldInfo f = controller.GetType().GetField("mService",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return f == null ? null : f.GetValue(controller) as ServiceInfo;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// What the row does not say out loud: already hired, already coming,
        /// too expensive, or blocked for a reason the game will give.
        /// </summary>
        public static string State(ServiceInfo service)
        {
            if (service == null) return "";
            try
            {
                if (service.mActive)
                {
                    if (service.mRecurring && service.CanBeCanceled) return ", hired, enter to cancel";
                    string why = Words.Clean(service.mAlreadyActiveToolTip);
                    return string.IsNullOrEmpty(why) ? ", already called" : ", already called: " + why;
                }

                string blocked = Words.Clean(service.mActiveButMissingRequirementToolTip);
                if (!string.IsNullOrEmpty(blocked)) return ", unavailable: " + blocked;

                int funds = 0;
                try { funds = Responder.Instance.ServicesModel.GetTotalFunds(); } catch { }
                if (service.mPrice > funds) return ", too expensive, you have " + Words.Money(funds);

                bool can = true;
                try { can = Responder.Instance.ServicesModel.CanRequestServiceFromPhone(service); } catch { }
                if (!can) return ", unavailable right now";
            }
            catch (Exception ex)
            {
                Bootstrap.Log("service state failed: " + ex.Message);
            }
            return "";
        }

        /// <summary>
        /// Hire, call or cancel a service - the same steps as the dialog's own
        /// ToggleService. Returns what happened, for speech.
        /// </summary>
        public static string Request(ServiceInfo service)
        {
            if (service == null) return null;
            string name = "that service";
            try { name = Words.Clean(service.mName); } catch { }

            bool wasActive = false;
            try { wasActive = service.mActive; } catch { }
            try
            {
                IServicesModel model = Responder.Instance.ServicesModel;
                service.mActive = !wasActive;
                if (!model.CanRequestServiceFromPhone(service))
                {
                    service.mActive = wasActive;
                    Bootstrap.Log("service refused: " + name);
                    return name + " is not available right now.";
                }
                if (!model.MakeServiceRequest(service))
                {
                    service.mActive = wasActive;
                    Bootstrap.Log("service request declined: " + name);
                    return name + " could not be arranged.";
                }

                int funds = 0;
                try { funds = model.GetTotalFunds(); } catch { }
                Bootstrap.Log("service " + (wasActive ? "cancelled: " : "requested: ") + name +
                              ", funds now " + funds);
                if (wasActive) return name + " cancelled.";
                return name + " called. They will arrive in a while. " + Words.Money(funds) + " left.";
            }
            catch (Exception ex)
            {
                try { service.mActive = wasActive; } catch { }
                Bootstrap.Log("service request failed: " + ex);
                return "Could not call " + name + ".";
            }
        }

        /// <summary>What pressing Enter on this row is about to do.</summary>
        public static string Action(ServiceInfo service)
        {
            if (service == null) return null;
            try
            {
                string name = Words.Clean(service.mName);
                if (string.IsNullOrEmpty(name)) name = "that service";
                if (service.mActive)
                {
                    if (service.mRecurring && service.CanBeCanceled) return "Cancelling " + name + ".";
                    return name + " is already coming.";
                }
                int funds = 0;
                try { funds = Responder.Instance.ServicesModel.GetTotalFunds(); } catch { }
                if (service.mPrice > funds)
                {
                    return "Not enough money for " + name + ". It costs " +
                           Words.Money(service.mPrice) + " and you have " + Words.Money(funds) + ".";
                }
                return "Calling " + name +
                       (service.mPrice > 0 ? ", " + Words.Money(service.mPrice) : "") + ".";
            }
            catch (Exception ex)
            {
                Bootstrap.Log("service action failed: " + ex.Message);
                return null;
            }
        }
    }
}
