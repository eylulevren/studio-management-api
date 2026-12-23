namespace StudioManagement.Models;

// Eğitmenin kimliğini, adını ve saatlik ücretini taşır.
public record Trainer(int Id, string Name, decimal HourlyFee);

// [Armanio] Ücret geçmişi: EffectiveFrom gününden başlayarak geçerli saatlik ücret.
// Ücret değişince eski satır kalır; geçmiş ayların hakedişi o günkü ücretle hesaplanır.
public record TrainerFee(int TrainerId, DateOnly EffectiveFrom, decimal HourlyFee);
