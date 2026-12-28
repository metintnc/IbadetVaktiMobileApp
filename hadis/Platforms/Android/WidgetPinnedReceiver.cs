using Android.Content;
using Microsoft.Maui.ApplicationModel;

namespace hadis.Platforms.Android
{
    /// <summary>
    /// Kullanıcı sistemin "Widget ekle" onay penceresini onaylayıp widget ana ekrana yerleştirildiğinde
    /// launcher tarafından tetiklenir. Ayarlar sayfası bu olayı dinleyerek "eklendi" bilgisini gösterir.
    /// </summary>
    [BroadcastReceiver(Enabled = true, Exported = false)]
    public class WidgetPinnedReceiver : BroadcastReceiver
    {
        /// <summary>Widget ana ekrana eklendiğinde ana iş parçacığında tetiklenir.</summary>
        public static event Action? Pinned;

        public override void OnReceive(Context? context, Intent? intent)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try { Pinned?.Invoke(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            });
        }
    }
}
