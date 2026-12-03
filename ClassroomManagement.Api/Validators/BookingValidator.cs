using ClassroomManagement.Api.DTOs;
using ClassroomManagement.Api.Repositories;

namespace ClassroomManagement.Api.Validators;

public enum BookingValidationResultType
{
    Valid,
    BadRequest,
    Conflict,
    NotFound
}

public record BookingValidationResult(BookingValidationResultType ResultType, string? ErrorMessage);

public class BookingValidator
{
    private readonly IClassroomRepository _classroomRepository;
    private readonly IBookingRepository _bookingRepository;

    public BookingValidator(IClassroomRepository classroomRepository, IBookingRepository bookingRepository)
    {
        _classroomRepository = classroomRepository;
        _bookingRepository = bookingRepository;
    }

    public async Task<BookingValidationResult> ValidateAsync(CreateBookingDto dto)
    {
        if (dto.ClassroomId == Guid.Empty)
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "ClassroomId є обов'язковим.");
        }

        if (string.IsNullOrWhiteSpace(dto.ReservedBy))
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "Поле 'Хто бронює' (ReservedBy) є обов'язковим.");
        }

        // КНРТ-20: Перевірка допустимості часу (час початку не може бути в минулому)
        // Допускаємо невеликий лаг (1 хвилину) для мережі/обробки
        if (dto.StartTime < DateTime.UtcNow.AddMinutes(-1))
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "Час початку не може бути в минулому.");
        }

        // КНРТ-20: Час початку повинен бути меншим за час закінчення
        if (dto.EndTime <= dto.StartTime)
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "Час закінчення повинен бути пізнішим за час початку.");
        }

        // Перевірка існування аудиторії
        var classroom = await _classroomRepository.GetByIdAsync(dto.ClassroomId);
        if (classroom == null)
        {
            return new BookingValidationResult(BookingValidationResultType.NotFound, $"Аудиторія з ID {dto.ClassroomId} не знайдена.");
        }

        // КНРТ-18: Перевірка перетину часу
        var conflict = await _bookingRepository.HasConflictAsync(dto.ClassroomId, dto.StartTime, dto.EndTime);
        if (conflict)
        {
            return new BookingValidationResult(BookingValidationResultType.Conflict, "Аудиторія вже заброньована на обраний час.");
        }

        return new BookingValidationResult(BookingValidationResultType.Valid, null);
    }

    /// <summary>
    /// Валідує можливість скасування бронювання (існування запису та початок у майбутньому за UTC).
    /// </summary>
    public async Task<BookingValidationResult> ValidateCancellationAsync(Guid bookingId)
    {
        if (bookingId == Guid.Empty)
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "Некоректний ідентифікатор бронювання.");
        }

        var booking = await _bookingRepository.GetByIdAsync(bookingId);
        if (booking == null)
        {
            return new BookingValidationResult(BookingValidationResultType.NotFound, $"Бронювання з ID {bookingId} не знайдено.");
        }

        var startTimeUtc = NormalizeToUtc(booking.StartTime);
        if (startTimeUtc <= DateTime.UtcNow)
        {
            return new BookingValidationResult(BookingValidationResultType.BadRequest, "Неможливо скасувати бронювання, яке вже почалося або завершилося.");
        }

        return new BookingValidationResult(BookingValidationResultType.Valid, null);
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
