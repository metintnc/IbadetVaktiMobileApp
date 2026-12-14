using hadis.Models;
using System.Text.Json;

namespace hadis.Services
{
    /// <summary>
    /// Kaydedilen ayetleri yöneten thread-safe servis
    /// </summary>
    public static class SavedAyahsService
    {
        private static readonly string FileName = Path.Combine(FileSystem.AppDataDirectory, "saved_ayahs.json");
        private static readonly SemaphoreSlim _lock = new(1, 1);
        private static List<SavedAyah>? _savedAyahs;
        private static bool _writesBlocked;

        public static async Task<List<SavedAyah>> GetSavedAyahsAsync()
        {
            await _lock.WaitAsync();
            try
            {
                return (await GetSavedAyahsInternalAsync()).ToList();
            }
            finally
            {
                _lock.Release();
            }
        }

        private static async Task<List<SavedAyah>> GetSavedAyahsInternalAsync()
        {
            if (_savedAyahs != null)
                return _savedAyahs;

            try
            {
                var json = await File.ReadAllTextAsync(FileName);
                var ayahs = JsonSerializer.Deserialize<List<SavedAyah>>(json);
                if (ayahs == null || ayahs.Any(ayah => ayah == null))
                    throw new JsonException("Expected a list of saved ayahs.");

                _writesBlocked = false;
                return _savedAyahs = ayahs;
            }
            catch (FileNotFoundException) when (!_writesBlocked)
            {
                return _savedAyahs = new List<SavedAyah>();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                System.Diagnostics.Debug.WriteLine($"Saved ayah load failed: {ex.Message}");
                _writesBlocked = true;
                try
                {
                    var backupPath = $"{FileName}.corrupt-{DateTime.UtcNow:yyyyMMddTHHmmssfffffffZ}-{Guid.NewGuid():N}";
                    File.Copy(FileName, backupPath);
                    _writesBlocked = false;
                    return _savedAyahs = new List<SavedAyah>();
                }
                catch (Exception backupError) when (backupError is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"Saved ayah backup failed: {backupError.Message}");
                    return new List<SavedAyah>();
                }
            }
        }

        public static async Task SaveAyahAsync(SavedAyah ayah)
        {
            await _lock.WaitAsync();
            try
            {
                var savedAyahs = await GetSavedAyahsInternalAsync();
                if (_writesBlocked || savedAyahs.Any(a => a.SureNo == ayah.SureNo && a.Number == ayah.Number))
                    return;

                var updatedAyahs = new List<SavedAyah>(savedAyahs) { ayah };
                await SaveToFileAsync(updatedAyahs);
                _savedAyahs = updatedAyahs;
            }
            finally
            {
                _lock.Release();
            }
        }

        public static async Task RemoveAyahAsync(SavedAyah ayah)
        {
            await _lock.WaitAsync();
            try
            {
                var savedAyahs = await GetSavedAyahsInternalAsync();
                if (_writesBlocked)
                    return;

                var index = savedAyahs.FindIndex(a => a.SureNo == ayah.SureNo && a.Number == ayah.Number);
                if (index < 0)
                    return;

                var updatedAyahs = new List<SavedAyah>(savedAyahs);
                updatedAyahs.RemoveAt(index);
                await SaveToFileAsync(updatedAyahs);
                _savedAyahs = updatedAyahs;
            }
            finally
            {
                _lock.Release();
            }
        }

        private static async Task SaveToFileAsync(List<SavedAyah> ayahs)
        {
            var tempPath = $"{FileName}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(tempPath, JsonSerializer.Serialize(ayahs));
                File.Move(tempPath, FileName, overwrite: true);
            }
            catch
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine($"Saved ayah temporary file cleanup failed: {ex.Message}");
                }

                throw;
            }
        }
    }
}
