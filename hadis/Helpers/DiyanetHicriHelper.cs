using System.Globalization;

namespace hadis.Helpers
{
    /// <summary>
    /// UmAlQuraCalendar kullanarak Hicri tarih hesaplayan yardımcı sınıf.
    /// Manuel yıl/ay tablosu tutma gereksinimini ortadan kaldırır.
    /// </summary>
    public static class DiyanetHicriHelper
    {
        private static readonly UmAlQuraCalendar _calendar = new();
        private static readonly int MinYear = _calendar.GetYear(_calendar.MinSupportedDateTime);
        private static readonly int MaxYear = _calendar.GetYear(_calendar.MaxSupportedDateTime);

        public static bool IsSupported(DateTime date) =>
            date >= _calendar.MinSupportedDateTime && date <= _calendar.MaxSupportedDateTime;

        public static bool IsSupportedMonth(int year, int month) =>
            year >= MinYear && year <= MaxYear && month is >= 1 and <= 12;

        public static readonly string[] HicriAylar =
        {
            "Muharrem", "Safer", "Rebiülevvel", "Rebiülahir",
            "Cemaziyelevvel", "Cemaziyelahir", "Recep", "Şaban",
            "Ramazan", "Şevval", "Zilkade", "Zilhicce"
        };

        /// <summary>
        /// Miladi tarihten Hicri tarihi dinamik olarak hesaplar.
        /// </summary>
        public static (int Gun, int Ay, int Yil) GetHicriTarih(DateTime miladi)
        {
            if (miladi < _calendar.MinSupportedDateTime) miladi = _calendar.MinSupportedDateTime;
            if (miladi > _calendar.MaxSupportedDateTime) miladi = _calendar.MaxSupportedDateTime;
            return (_calendar.GetDayOfMonth(miladi), _calendar.GetMonth(miladi), _calendar.GetYear(miladi));
        }

        /// <summary>
        /// Formatlı Hicri tarih: "🌙 14 Safer 1448"
        /// </summary>
        public static string GetHicriTarihFormatli(DateTime miladi)
        {
            if (!IsSupported(miladi)) return "🌙 —";
            var (gun, ay, yil) = GetHicriTarih(miladi);
            return $"🌙 {gun} {HicriAylar[ay - 1]} {yil}";
        }

        /// <summary>
        /// Bir Hicri ayın gün sayısını döndürür (29 veya 30).
        /// </summary>
        public static int GetDaysInMonth(int yil, int ay)
        {
            return IsSupportedMonth(yil, ay) ? _calendar.GetDaysInMonth(yil, ay) : 0;
        }

        /// <summary>
        /// Hicri tarihten Miladi tarihe çevirir.
        /// </summary>
        public static DateTime HicriToMiladi(int yil, int ay, int gun)
        {
            if (gun < 1 || gun > GetDaysInMonth(yil, ay)) return DateTime.MinValue;
            return _calendar.ToDateTime(yil, ay, gun, 0, 0, 0, 0);
        }
    }
}
