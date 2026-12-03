using System;
using System.Threading;
using System.Windows.Forms;

namespace LiteFence
{
    internal static class Program
    {
        private const string MutexName = @"Local\LiteFence_SingleInstance_Mutex";
        private const string WakeEventName = @"Local\LiteFence_Wakeup_Event";

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (EventWaitHandle wake = EventWaitHandle.OpenExisting(WakeEventName))
                        {
                            wake.Set();
                        }
                    }
                    catch
                    {
                    }
                    return;
                }

                NativeMethods.EnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using (EventWaitHandle wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName))
                using (FenceManager manager = new FenceManager())
                {
                    SynchronizationContext uiContext = SynchronizationContext.Current;
                    RegisteredWaitHandle reg = ThreadPool.RegisterWaitForSingleObject(
                        wakeEvent,
                        delegate(object state, bool timedOut)
                        {
                            if (!timedOut && uiContext != null)
                            {
                                uiContext.Post(delegate { manager.WakeUpAndRestore(); }, null);
                            }
                        },
                        null,
                        -1,
                        false);

                    try
                    {
                        Application.Run(manager);
                    }
                    finally
                    {
                        reg.Unregister(null);
                    }
                }
            }
        }
    }
}
