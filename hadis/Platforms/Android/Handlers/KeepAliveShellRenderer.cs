using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Android.Content;
using AndroidX.Fragment.App;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;

namespace hadis.Platforms.Android
{
    /// <summary>
    /// MAUI Shell, sekme değiştirirken önceki sekme dışındaki tüm sekme fragment'lerini yok eder.
    /// Bir sekmeye dönüldüğünde sayfanın native görünümü baştan eklenir; güvenli alan boşlukları
    /// geç uygulandığı için içerik önce yukarıda çizilir, sonra aşağı kayar ve geçiş yavaş hissedilir.
    /// Bu renderer sekme fragment'lerini yok etmek yerine gizler/gösterir, böylece her sekme bir kez
    /// kurulur ve sonraki geçişler anında olur.
    /// </summary>
    public class KeepAliveShellRenderer : ShellRenderer
    {
        public KeepAliveShellRenderer()
        {
        }

        public KeepAliveShellRenderer(Context context) : base(context)
        {
        }

        protected override IShellItemRenderer CreateShellItemRenderer(ShellItem shellItem)
            => new KeepAliveShellItemRenderer(this);
    }

    public class KeepAliveShellItemRenderer : ShellItemRenderer
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private static readonly FieldInfo? FragmentMapField =
            typeof(ShellItemRendererBase).GetField("_fragmentMap", PrivateInstance);

        private static readonly FieldInfo? CurrentFragmentField =
            typeof(ShellItemRendererBase).GetField("_currentFragment", PrivateInstance);

        [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(ShellItemRendererBase))]
        public KeepAliveShellItemRenderer(IShellContext shellContext) : base(shellContext)
        {
        }

        protected override Task<bool> HandleFragmentUpdate(
            ShellNavigationSource navSource, ShellSection shellSection, Page page, bool animated)
        {
            if (navSource == ShellNavigationSource.ShellSectionChanged && TrySwitchTab(shellSection))
                return Task.FromResult(true);

            // Alan bulunamazsa veya durum beklenenden farklıysa Shell'in kendi davranışı çalışır.
            return base.HandleFragmentUpdate(navSource, shellSection, page, animated);
        }

        private bool TrySwitchTab(ShellSection shellSection)
        {
            try
            {
                if (FragmentMapField?.GetValue(this) is not Dictionary<Element, IShellObservableFragment> fragmentMap
                    || CurrentFragmentField is null
                    || CurrentFragmentField.GetValue(this) is not IShellObservableFragment current)
                    return false;

                // Yalnızca görünen sekmenin köküne geçiş; içeride açılmış sayfa varsa Shell'e bırak.
                if (shellSection != ShellSection || ShellSection.Stack.Count != 1)
                    return false;

                if (!fragmentMap.TryGetValue(ShellSection, out var target))
                {
                    target = GetOrCreateFragmentForTab(ShellSection);
                    fragmentMap[ShellSection] = target;
                }

                if (target == current)
                    return true;

                var transaction = ChildFragmentManager.BeginTransaction();
                transaction.Hide(current.Fragment);
                if (!target.Fragment.IsAdded)
                    transaction.Add(GetNavigationTarget().Id, target.Fragment);
                transaction.Show(target.Fragment);
                transaction.CommitAllowingStateLoss();

                CurrentFragmentField.SetValue(this, target);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepAliveShell geçişi başarısız, varsayılana dönülüyor: {ex.Message}");
                return false;
            }
        }
    }
}
