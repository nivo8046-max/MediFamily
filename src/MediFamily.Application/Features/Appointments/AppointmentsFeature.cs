using FluentValidation;
using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.Appointments;

// DTOs
public record AppointmentDto(
    Guid Id,
    Guid FamilyMemberId,
    string MemberDisplayName,
    string DoctorName,
    string Specialty,
    string ClinicOrHospitalName,
    string? LocationAddress,
    DateTime AppointmentDateTime,
    string? Notes,
    int ReminderMinutesBefore,
    bool IsCompleted
);

// QUERY: Get Upcoming Appointments
public record GetUpcomingAppointmentsQuery(
    Guid? FamilyMemberId,
    Guid? FamilyGroupId
) : IRequest<ApiResponse<List<AppointmentDto>>>;

public class GetUpcomingAppointmentsQueryHandler : IRequestHandler<GetUpcomingAppointmentsQuery, ApiResponse<List<AppointmentDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetUpcomingAppointmentsQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<AppointmentDto>>> Handle(GetUpcomingAppointmentsQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var query = _context.MedicalAppointments
            .Include(a => a.FamilyMember)
            .Where(a => !a.IsDeleted && !a.IsCompleted && a.AppointmentDateTime >= now);

        if (request.FamilyMemberId.HasValue)
        {
            query = query.Where(a => a.FamilyMemberId == request.FamilyMemberId.Value);
        }
        else if (request.FamilyGroupId.HasValue)
        {
            query = query.Where(a => a.FamilyMember.FamilyGroupId == request.FamilyGroupId.Value);
        }

        var appointments = await query
            .OrderBy(a => a.AppointmentDateTime)
            .ToListAsync(cancellationToken);

        var dtos = appointments.Select(a => new AppointmentDto(
            a.Id,
            a.FamilyMemberId,
            a.FamilyMember.DisplayName,
            a.DoctorName,
            a.Specialty,
            a.ClinicOrHospitalName,
            a.LocationAddress,
            a.AppointmentDateTime,
            a.Notes,
            a.ReminderMinutesBefore,
            a.IsCompleted
        )).ToList();

        return ApiResponse<List<AppointmentDto>>.Ok(dtos);
    }
}

// COMMAND: Create Appointment
public record CreateAppointmentCommand(
    Guid FamilyMemberId,
    string DoctorName,
    string Specialty,
    string ClinicOrHospitalName,
    string? LocationAddress,
    DateTime AppointmentDateTime,
    string? Notes,
    int ReminderMinutesBefore
) : IRequest<ApiResponse<AppointmentDto>>;

public class CreateAppointmentCommandValidator : AbstractValidator<CreateAppointmentCommand>
{
    public CreateAppointmentCommandValidator()
    {
        RuleFor(v => v.FamilyMemberId).NotEmpty();
        RuleFor(v => v.DoctorName).NotEmpty().MaximumLength(100);
        RuleFor(v => v.Specialty).NotEmpty().MaximumLength(100);
        RuleFor(v => v.ClinicOrHospitalName).NotEmpty().MaximumLength(150);
        RuleFor(v => v.AppointmentDateTime).GreaterThan(DateTime.UtcNow.AddMinutes(-5));
    }
}

public class CreateAppointmentCommandHandler : IRequestHandler<CreateAppointmentCommand, ApiResponse<AppointmentDto>>
{
    private readonly IApplicationDbContext _context;

    public CreateAppointmentCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<AppointmentDto>> Handle(CreateAppointmentCommand request, CancellationToken cancellationToken)
    {
        var member = await _context.FamilyMembers.FindAsync(new object[] { request.FamilyMemberId }, cancellationToken);
        if (member == null || member.IsDeleted)
            throw new NotFoundException(nameof(FamilyMember), request.FamilyMemberId);

        var appointment = new MedicalAppointment
        {
            FamilyMemberId = member.Id,
            DoctorName = request.DoctorName.Trim(),
            Specialty = request.Specialty.Trim(),
            ClinicOrHospitalName = request.ClinicOrHospitalName.Trim(),
            LocationAddress = request.LocationAddress?.Trim(),
            AppointmentDateTime = request.AppointmentDateTime,
            Notes = request.Notes?.Trim(),
            ReminderMinutesBefore = request.ReminderMinutesBefore > 0 ? request.ReminderMinutesBefore : 120,
            CreatedAt = DateTime.UtcNow
        };

        _context.MedicalAppointments.Add(appointment);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new AppointmentDto(
            appointment.Id,
            member.Id,
            member.DisplayName,
            appointment.DoctorName,
            appointment.Specialty,
            appointment.ClinicOrHospitalName,
            appointment.LocationAddress,
            appointment.AppointmentDateTime,
            appointment.Notes,
            appointment.ReminderMinutesBefore,
            appointment.IsCompleted
        );

        return ApiResponse<AppointmentDto>.Ok(dto, "Appointment scheduled successfully.");
    }
}

// COMMAND: Complete Appointment
public record CompleteAppointmentCommand(Guid AppointmentId) : IRequest<ApiResponse<bool>>;

public class CompleteAppointmentCommandHandler : IRequestHandler<CompleteAppointmentCommand, ApiResponse<bool>>
{
    private readonly IApplicationDbContext _context;

    public CompleteAppointmentCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<bool>> Handle(CompleteAppointmentCommand request, CancellationToken cancellationToken)
    {
        var appointment = await _context.MedicalAppointments.FindAsync(new object[] { request.AppointmentId }, cancellationToken);
        if (appointment == null || appointment.IsDeleted)
            throw new NotFoundException(nameof(MedicalAppointment), request.AppointmentId);

        appointment.IsCompleted = true;
        appointment.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);
        return ApiResponse<bool>.Ok(true, "Appointment marked as completed.");
    }
}
