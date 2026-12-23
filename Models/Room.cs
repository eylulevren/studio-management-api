namespace StudioManagement.Models;

// Oturumların bağlandığı salonun kimliğini ve adını taşır.
public record Room(
    int Id,
    string Name,
    int? Capacity = null); // [Armanio] bir derse en çok kaç üye; null = sınırsız
