namespace hadis.Helpers
{
    internal static class LocationCountry
    {
        public static string Normalize(string? name) => name?.Trim() switch
        {
            null or "" or "Turkey" or "T�rkiye" or "Türkiye" => "Türkiye",
            "Germany" or "Deutschland" => "Almanya",
            "Azerbaijan" or "Azərbaycan" => "Azerbaycan",
            "Saudi Arabia" or "S. Arabistan" => "Suudi Arabistan",
            var country => country
        };

        public static string FromPlacemark(Placemark place) => place.CountryCode?.ToUpperInvariant() switch
        {
            "TR" => "Türkiye",
            "DE" => "Almanya",
            "AZ" => "Azerbaycan",
            "SA" => "Suudi Arabistan",
            _ => Normalize(place.CountryName)
        };
    }
}
