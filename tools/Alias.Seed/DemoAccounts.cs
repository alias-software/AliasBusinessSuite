namespace Alias.Seed;

/// <summary>
/// Invented accounts that fill more than one page of the Atlas list before any sync. No real company: every name is a play
/// on words marked "démo" or "تجريبي". Codes are ASCII and unique whatever their case (D-40), and never start with
/// <c>MOCK-</c>, the prefix of the mock ERP. Phones use the mock ERP's <c>+212 5 00 00</c> range; e-mail addresses are
/// added by the seeder in <see cref="SyntheticSeeder.EmailDomain"/>.
/// </summary>
internal static class DemoAccounts
{
    public static readonly (string Name, string? Code, string? Ice, string? Phone, string City)[] Atlas =
    {
        ("Dromadaire Bleu Textile (démo)", "ATL-004", "000000000000104", "+212 5 00 00 01 04", "Casablanca"),
        ("Théière Volante Import (démo)", "ATL-005", "000000000000105", null, "Fès"),
        ("Oranges Quadrillées (démo)", "atl-006", "000000000000106", "+212 5 00 00 01 06", "Berkane"),
        ("Tapis Parlants du Moyen Atlas (démo)", "ATL-007", null, "+212 5 00 00 01 07", "Khénifra"),
        ("Lanterne Curieuse Éclairage (démo)", "ATL-008", "000000000000108", "+212 5 00 00 01 08", "Marrakech"),
        ("Phare Endormi Marine (démo)", null, "000000000000109", null, "El Jadida"),
        ("Cigogne Pressée Transport (démo)", "ATL-010", "000000000000110", "+212 5 00 00 01 10", "Rabat"),
        ("Zellige Imaginaire (démo)", "ATL-011", "000000000000111", "+212 5 00 00 01 11", "Tétouan"),
        ("Menthe Électrique Boissons (démo)", "ATL-012", null, "+212 5 00 00 01 12", "Meknès"),
        ("Dune Portable Loisirs (démo)", "ATL-013", "000000000000113", null, "Merzouga"),
        ("Sardine Diplomate Conserverie (démo)", "atl-014", "000000000000114", "+212 5 00 00 01 14", "Safi"),
        ("Olivier Bavard Huiles (démo)", "ATL-015", "000000000000115", "+212 5 00 00 01 15", "Ouezzane"),
        ("Cèdre Distrait Menuiserie (démo)", "ATL-016", "000000000000116", "+212 5 00 00 01 16", "Ifrane"),
        ("Caravane Immobile Logistique (démo)", null, null, null, "Zagora"),
        ("Safran Invisible Épices (démo)", "ATL-018", "000000000000118", "+212 5 00 00 01 18", "Taliouine"),
        ("Pastèque Carrée Primeurs (démo)", "ATL-019", "000000000000119", "+212 5 00 00 01 19", "Zagora"),
        ("Babouche Géante Cuir (démo)", "ATL-020", "000000000000120", "+212 5 00 00 01 20", "Fès"),
        ("Nuage Fictif Informatique (démo)", "ATL-021", "000000000000121", null, "Casablanca"),
        ("Pont Sans Rivière Travaux (démo)", "atl-022", null, "+212 5 00 00 01 22", "Kénitra"),
        ("Horloge Molle Mécanique (démo)", "ATL-023", "000000000000123", "+212 5 00 00 01 23", "Settat"),
        ("Grenade Polie Cosmétique (démo)", "ATL-024", "000000000000124", "+212 5 00 00 01 24", "Béni Mellal"),
        ("Vague Carrée Surf (démo)", null, "000000000000125", null, "Taghazout"),
        ("Écureuil Comptable Services (démo)", "ATL-026", "000000000000126", "+212 5 00 00 01 26", "Salé"),
        ("Rose Pensive des Oasis (démo)", "ATL-027", null, "+212 5 00 00 01 27", "Kelaat M'Gouna"),
        ("Citron Musical Studio (démo)", "ATL-028", "000000000000128", "+212 5 00 00 01 28", "Agadir"),
        ("Montgolfière Terrestre Voyages (démo)", "ATL-029", "000000000000129", null, "Marrakech"),
        ("Fourmi Géante Bâtiment (démo)", "atl-030", "000000000000130", "+212 5 00 00 01 30", "Oujda"),
        ("Miel Imprimé Papeterie (démo)", "ATL-031", "000000000000131", "+212 5 00 00 01 31", "Nador"),
        ("Hibou Matinal Sécurité (démo)", "ATL-032", null, "+212 5 00 00 01 32", "Tanger"),
        ("Sable Repassé Pressing (démo)", null, "000000000000133", null, "Laâyoune"),
        ("Coquille Fictive Emballage (démo)", "ATL-034", "000000000000134", "+212 5 00 00 01 34", "Essaouira"),
        ("شركة القمر المربع (تجريبي)", "ATL-035", "000000000000135", "+212 5 00 00 01 35", "الدار البيضاء"),
        ("مخبزة الغيمة الخيالية (تجريبي)", "ATL-036", "000000000000136", "+212 5 00 00 01 36", "فاس"),
        ("تعاونية الجمل الأزرق (تجريبي)", "ATL-037", null, null, "زاكورة"),
        ("مكتبة الفانوس الطائر (تجريبي)", "atl-038", "000000000000138", "+212 5 00 00 01 38", "الرباط"),
        ("مصنع السجاد المتكلم (تجريبي)", "ATL-039", "000000000000139", "+212 5 00 00 01 39", "مراكش"),
        ("نقل اللقلق المستعجل (تجريبي)", "ATL-040", "000000000000140", "+212 5 00 00 01 40", "طنجة"),
        ("زيوت الزيتونة الحالمة (تجريبي)", null, "000000000000141", null, "مكناس"),
        ("حلويات القنفذ المبتسم (تجريبي)", "ATL-042", null, "+212 5 00 00 01 42", "وجدة")
    };
}
