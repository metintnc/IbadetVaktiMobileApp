namespace hadis.Helpers
{
    internal static class NavigationGuard
    {
        private static int _pushing;

        public static async Task PushAsync<TPage>(INavigation navigation, Func<TPage> createPage)
            where TPage : Page
        {
            if (Interlocked.Exchange(ref _pushing, 1) != 0) return;
            try
            {
                if (navigation.NavigationStack.LastOrDefault() is TPage) return;
                await navigation.PushAsync(createPage());
            }
            finally
            {
                Interlocked.Exchange(ref _pushing, 0);
            }
        }
    }
}
