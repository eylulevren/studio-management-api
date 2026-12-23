using System.ComponentModel.DataAnnotations;

namespace StudioManagement.DTOs;

// Seçim listeleriyle eğitmen ücreti için API’nin aldığı ve gönderdiği alanları tanımlar.
public record LookupDto(int Id, string Name);
public record TrainerFeeDto(int TrainerId, decimal HourlyFee, string Currency);

// [Armanio] Eğitmen listesi artık ücreti de taşır; kartlarda ayrı istek gerekmez.
public record TrainerDto(int Id, string Name, decimal HourlyFee, string Currency);

public class TrainerFeeRequest
{
    [Required(ErrorMessage = "Saatlik ücret zorunludur.")]
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Ücret 0 ile 1000000 arasında olmalıdır.")]
    public decimal? HourlyFee { get; set; }
}

// [Armanio] Salon ve ders türü ekleme/düzenleme gövdesi: {"name":"Sala Aurora"}
public class NameRequest
{
    [Required(ErrorMessage = "Ad zorunludur.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Ad 2-100 karakter olmalıdır.")]
    public string Name { get; set; } = "";
}

// [Armanio] Salon listesi kontenjanı da taşır.
public record RoomDto(int Id, string Name, int? Capacity);

// [Armanio] Salon gövdesi: {"name":"Sala Aurora","capacity":15}. capacity gönderilmezse korunur, 0 sınırı kaldırır.
public class RoomRequest : NameRequest
{
    [Range(0, 1000, ErrorMessage = "Kontenjan 0 ile 1000 arasında olmalıdır.")]
    public int? Capacity { get; set; }
}

// [Armanio] Eğitmen ekleme/düzenleme gövdesi: {"name":"Selin Aras","hourlyFee":750}
public class TrainerRequest
{
    [Required(ErrorMessage = "Eğitmen adı zorunludur.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Eğitmen adı 2-100 karakter olmalıdır.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Saatlik ücret zorunludur.")]
    [Range(typeof(decimal), "0", "1000000", ErrorMessage = "Ücret 0 ile 1000000 arasında olmalıdır.")]
    public decimal? HourlyFee { get; set; }
}
