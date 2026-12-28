using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Android.Content;
using Android.OS;
using AndroidX.Core.View;
using AndroidX.Fragment.App;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;
using AView = Android.Views.View;

namespace hadis.Platforms.Android
{
    /// <summary>
    /// MAUI Shell, sekme değiştirirken önceki sekme dışındaki tüm sekme fragment'lerini yok eder.
    /// Bir sekmeye dönüldüğünde sayfanın native görünümü baştan eklenir; güvenli alan boşlukları
    /// geç uygulandığı için içerik önce yukarıda çizilir, sonra aşağı kayar ve geçiş yavaş hissedilir.
    ///
    /// Bu renderer:
    ///  1) sekme fragment'lerini yok etmek yerine gizler/gösterir (sonraki geçişler anında olur),
    ///  2) uygulama açıldıktan sonra, ana iş parçacığı boştayken diğer sekmeleri sırayla ve
    ///     kullanıcıya görünmeden önceden kurar (native görünüm, güvenli alanlar, ilk çizim),
    ///  3) önceden kurulmamış bir sekmeye erken dokunulursa, sekmeyi hazır olana kadar şeffaf tutarak
    ///     kaymayı gizler; bu sürede eski sayfa görünür kalır.
    /// Native görünümler yalnızca UI iş parçacığında kurulabildiği için önceden kurma işi tek tek,
    /// iş parçacığı boşken (IdleHandler) ve aralıklı yapılır; veri ve ağ işleri zaten arka plandadır.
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

        private const int SettleFrames = 4;
        private const int SettleTimeoutMs = 400;
        private const int PrewarmStartDelayMs = 1500;
        private const int PrewarmGapMs = 500;

        private PendingReveal? _pending;
        private bool _prewarmScheduled;
        private bool _destroyed;

        [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(ShellItemRendererBase))]
        public KeepAliveShellItemRenderer(IShellContext shellContext) : base(shellContext)
        {
        }

        public override void OnResume()
        {
            base.OnResume();

            if (!_prewarmScheduled)
            {
                _prewarmScheduled = true;
                SchedulePrewarm(PrewarmStartDelayMs);
            }
        }

        public override void OnDestroy()
        {
            _destroyed = true;
            _pending = null;
            base.OnDestroy();
        }

        protected override Task<bool> HandleFragmentUpdate(
            ShellNavigationSource navSource, ShellSection shellSection, Page page, bool animated)
        {
            // Bekleyen bir sekme açılışı/önceden kurma varsa, durum tutarlı kalsın diye önce onu tamamla.
            _pending?.Complete();

            if (navSource == ShellNavigationSource.ShellSectionChanged && TrySwitchTab(shellSection))
                return Task.FromResult(true);

            // Alan bulunamazsa veya durum beklenenden farklıysa Shell'in kendi davranışı çalışır.
            return base.HandleFragmentUpdate(navSource, shellSection, page, animated);
        }

        private bool TryGetState(
            [NotNullWhen(true)] out Dictionary<Element, IShellObservableFragment>? fragmentMap,
            [NotNullWhen(true)] out IShellObservableFragment? current)
        {
            fragmentMap = FragmentMapField?.GetValue(this) as Dictionary<Element, IShellObservableFragment>;
            current = CurrentFragmentField?.GetValue(this) as IShellObservableFragment;
            return fragmentMap is not null && current is not null;
        }

        private bool TrySwitchTab(ShellSection shellSection)
        {
            try
            {
                if (!TryGetState(out var fragmentMap, out var current))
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

                if (!target.Fragment.IsAdded && TryFirstVisit(current, target))
                {
                    CurrentFragmentField!.SetValue(this, target);
                    return true;
                }

                var transaction = ChildFragmentManager.BeginTransaction();
                transaction.Hide(current.Fragment);
                if (!target.Fragment.IsAdded)
                    transaction.Add(GetNavigationTarget().Id, target.Fragment);
                transaction.Show(target.Fragment);
                transaction.CommitAllowingStateLoss();

                CurrentFragmentField!.SetValue(this, target);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepAliveShell geçişi başarısız, varsayılana dönülüyor: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Henüz kurulmamış bir sekme açılırken görünümü hemen kurar ve güvenli alan boşluklarını ilk
        /// çizimden önce ister. Yeni sekme, boşluklar oturana kadar şeffaf tutulur; bu sürede eski sayfa
        /// görünür kalır, böylece ne kayma ne de boş ekran görünür.
        /// </summary>
        private bool TryFirstVisit(IShellObservableFragment current, IShellObservableFragment target)
        {
            try
            {
                var transaction = ChildFragmentManager.BeginTransaction();
                transaction.Add(GetNavigationTarget().Id, target.Fragment);
                transaction.Show(target.Fragment);
                transaction.CommitNowAllowingStateLoss();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepAliveShell ilk açılış eşzamanlı eklenemedi: {ex.Message}");
                return false;
            }

            var view = target.Fragment.View;
            if (view is null)
                return true;

            view.Alpha = 0f;
            ViewCompat.RequestApplyInsets(view);
            _pending = new PendingReveal(this, view, hideWhenDone: current.Fragment, continuePrewarm: true);
            _pending.Start();
            return true;
        }

        // ---- Önceden kurma (pre-warm) ----

        private void SchedulePrewarm(int delayMs)
        {
            var root = View;
            if (root is null || _destroyed)
                return;

            // Önce sabit bir bekleme, sonra ana iş parçacığı kuyruğu boşalınca çalış.
            root.PostDelayed(() =>
            {
                if (!_destroyed)
                    Looper.MyQueue()?.AddIdleHandler(new OneShotIdleHandler(PrewarmNext));
            }, delayMs);
        }

        private void PrewarmNext()
        {
            try
            {
                if (_destroyed)
                    return;

                if (_pending is not null)
                {
                    SchedulePrewarm(PrewarmGapMs);
                    return;
                }

                if (!TryGetState(out var fragmentMap, out var current))
                    return;

                // İçeride açılmış bir sayfa varken kurma; sakinleşince devam et.
                if (ShellSection.Stack.Count != 1)
                {
                    SchedulePrewarm(1000);
                    return;
                }

                foreach (var section in ((IShellItemController)ShellItem).GetItems())
                {
                    if (!fragmentMap.TryGetValue(section, out var fragment))
                    {
                        fragment = GetOrCreateFragmentForTab(section);
                        fragmentMap[section] = fragment;
                    }

                    if (fragment.Fragment.IsAdded)
                        continue;

                    WarmTab(fragment);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepAliveShell önceden kurma başarısız: {ex.Message}");
            }
        }

        /// <summary>
        /// Sekmeyi, görünen sayfanın hemen altına (negatif Z) ve neredeyse şeffaf olarak ekler. Böylece
        /// görünüm yerleşir, güvenli alanlar uygulanır ve ilk çizim (arka plan görseli, bulanıklık) yapılır;
        /// dokunmalar görünen sayfaya gider. Oturunca fragment gizlenir.
        /// </summary>
        private void WarmTab(IShellObservableFragment target)
        {
            try
            {
                var transaction = ChildFragmentManager.BeginTransaction();
                transaction.Add(GetNavigationTarget().Id, target.Fragment);
                transaction.Show(target.Fragment);
                transaction.CommitNowAllowingStateLoss();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepAliveShell sekme önceden eklenemedi: {ex.Message}");
                return;
            }

            var view = target.Fragment.View;
            if (view is null)
                return;

            view.TranslationZ = -1f;
            view.Alpha = 0.02f;
            ViewCompat.RequestApplyInsets(view);
            _pending = new PendingReveal(this, view, hideWhenDone: target.Fragment, continuePrewarm: true);
            _pending.Start();
        }

        private sealed class OneShotIdleHandler : Java.Lang.Object, MessageQueue.IIdleHandler
        {
            private readonly Action _action;

            public OneShotIdleHandler(Action action) => _action = action;

            public bool QueueIdle()
            {
                _action();
                return false;
            }
        }

        /// <summary>
        /// Bir görünümün birkaç kare boyunca oturmasını bekler; sonra opaklığı/Z'yi eski haline getirir ve
        /// istenen fragment'i gizler. Zaman aşımı veya başka bir geçiş araya girerse hemen tamamlanır.
        /// </summary>
        private sealed class PendingReveal
        {
            private readonly KeepAliveShellItemRenderer _owner;
            private readonly AView _view;
            private readonly Fragment _hideWhenDone;
            private readonly bool _continuePrewarm;
            private readonly Java.Lang.Runnable _stepRunnable;
            private int _frames;
            private bool _done;

            public PendingReveal(KeepAliveShellItemRenderer owner, AView view, Fragment hideWhenDone, bool continuePrewarm)
            {
                _owner = owner;
                _view = view;
                _hideWhenDone = hideWhenDone;
                _continuePrewarm = continuePrewarm;
                _stepRunnable = new Java.Lang.Runnable(Step);
            }

            public void Start()
            {
                _view.PostOnAnimation(_stepRunnable);
                _view.PostDelayed(Complete, SettleTimeoutMs);
            }

            private void Step()
            {
                if (_done)
                    return;

                if (++_frames < SettleFrames)
                    _view.PostOnAnimation(_stepRunnable);
                else
                    Complete();
            }

            public void Complete()
            {
                if (_done)
                    return;

                _done = true;
                if (ReferenceEquals(_owner._pending, this))
                    _owner._pending = null;

                if (_owner._destroyed)
                    return;

                // Önce fragment'i EŞZAMANLI gizle, opaklığı ve Z'yi ondan sonra sıfırla: aksi halde gizleme
                // ertelenirse önceden kurulan sekme araya giren bir karede tam opak görünüp titreme yapar.
                try
                {
                    if (_hideWhenDone.IsAdded && !_hideWhenDone.IsHidden)
                    {
                        var transaction = _owner.ChildFragmentManager.BeginTransaction();
                        transaction.Hide(_hideWhenDone);
                        transaction.CommitNowAllowingStateLoss();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"KeepAliveShell sekme gizlenemedi, ertelenerek denenecek: {ex.Message}");
                    try
                    {
                        var fallback = _owner.ChildFragmentManager.BeginTransaction();
                        fallback.Hide(_hideWhenDone);
                        fallback.CommitAllowingStateLoss();
                    }
                    catch (Exception ex2)
                    {
                        System.Diagnostics.Debug.WriteLine($"KeepAliveShell sekme gizlenemedi: {ex2.Message}");
                    }
                }

                _view.Alpha = 1f;
                _view.TranslationZ = 0f;

                if (_continuePrewarm && !_owner._destroyed)
                    _owner.SchedulePrewarm(PrewarmGapMs);
            }
        }
    }
}
