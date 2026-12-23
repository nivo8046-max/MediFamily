using FluentValidation;
using MediatR;
using MediFamily.Application.Common.Exceptions;
using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Common.Models;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MediFamily.Application.Features.HealthRecords;

// DTOs
public record HealthRecordDto(
    Guid Id,
    Guid FamilyMemberId,
    string MemberDisplayName,
    string Title,
    HealthRecordType Type,
    DateTime RecordDate,
    string FileUrl,
    string StorageFileName,
    string ContentType,
    long FileSizeBytes,
    string? DoctorOrFacility,
    string? Tags,
    string? Notes
);

// QUERY: Get Health Records by Member
public record GetHealthRecordsByMemberQuery(
    Guid FamilyMemberId,
    HealthRecordType? FilterType,
    string? SearchQuery
) : IRequest<ApiResponse<List<HealthRecordDto>>>;

public class GetHealthRecordsByMemberQueryHandler : IRequestHandler<GetHealthRecordsByMemberQuery, ApiResponse<List<HealthRecordDto>>>
{
    private readonly IApplicationDbContext _context;

    public GetHealthRecordsByMemberQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<ApiResponse<List<HealthRecordDto>>> Handle(GetHealthRecordsByMemberQuery request, CancellationToken cancellationToken)
    {
        var query = _context.HealthRecords
            .Include(r => r.FamilyMember)
            .Where(r => r.FamilyMemberId == request.FamilyMemberId && !r.IsDeleted);

        if (request.FilterType.HasValue)
        {
            query = query.Where(r => r.Type == request.FilterType.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.SearchQuery))
        {
            var search = request.SearchQuery.Trim().ToLower();
            query = query.Where(r => r.Title.ToLower().Contains(search) ||
                                     (r.DoctorOrFacility != null && r.DoctorOrFacility.ToLower().Contains(search)) ||
                                     (r.Tags != null && r.Tags.ToLower().Contains(search)));
        }

        var records = await query
            .OrderByDescending(r => r.RecordDate)
            .ToListAsync(cancellationToken);

        var dtos = records.Select(r => new HealthRecordDto(
            r.Id,
            r.FamilyMemberId,
            r.FamilyMember.DisplayName,
            r.Title,
            r.Type,
            r.RecordDate,
            r.FileUrl,
            r.StorageFileName,
            r.ContentType,
            r.FileSizeBytes,
            r.DoctorOrFacility,
            r.Tags,
            r.Notes
        )).ToList();

        return ApiResponse<List<HealthRecordDto>>.Ok(dtos);
    }
}

// COMMAND: Upload Health Record
public record UploadHealthRecordCommand(
    Guid FamilyMemberId,
    string Title,
    HealthRecordType Type,
    DateTime RecordDate,
    string? DoctorOrFacility,
    string? Tags,
    string? Notes,
    Stream FileStream,
    string FileName,
    string ContentType,
    long FileSizeBytes
) : IRequest<ApiResponse<HealthRecordDto>>;

public class UploadHealthRecordCommandHandler : IRequestHandler<UploadHealthRecordCommand, ApiResponse<HealthRecordDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICloudStorageService _cloudStorage;

    public UploadHealthRecordCommandHandler(IApplicationDbContext context, ICloudStorageService cloudStorage)
    {
        _context = context;
        _cloudStorage = cloudStorage;
    }

    public async Task<ApiResponse<HealthRecordDto>> Handle(UploadHealthRecordCommand request, CancellationToken cancellationToken)
    {
        var member = await _context.FamilyMembers.FindAsync(new object[] { request.FamilyMemberId }, cancellationToken);
        if (member == null || member.IsDeleted)
            throw new NotFoundException(nameof(FamilyMember), request.FamilyMemberId);

        // Upload file to cloud / local storage abstraction
        var (fileUrl, storageKey) = await _cloudStorage.UploadFileAsync(
            request.FileStream,
            request.FileName,
            request.ContentType,
            cancellationToken);

        var record = new HealthRecord
        {
            FamilyMemberId = member.Id,
            Title = request.Title.Trim(),
            Type = request.Type,
            RecordDate = request.RecordDate,
            FileUrl = fileUrl,
            StorageFileName = storageKey,
            ContentType = request.ContentType,
            FileSizeBytes = request.FileSizeBytes,
            DoctorOrFacility = request.DoctorOrFacility?.Trim(),
            Tags = request.Tags?.Trim(),
            Notes = request.Notes?.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _context.HealthRecords.Add(record);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = new HealthRecordDto(
            record.Id,
            member.Id,
            member.DisplayName,
            record.Title,
            record.Type,
            record.RecordDate,
            record.FileUrl,
            record.StorageFileName,
            record.ContentType,
            record.FileSizeBytes,
            record.DoctorOrFacility,
            record.Tags,
            record.Notes
        );

        return ApiResponse<HealthRecordDto>.Ok(dto, "Health record uploaded successfully.");
    }
}

// COMMAND: Delete Health Record
public record DeleteHealthRecordCommand(Guid RecordId) : IRequest<ApiResponse<bool>>;

public class DeleteHealthRecordCommandHandler : IRequestHandler<DeleteHealthRecordCommand, ApiResponse<bool>>
{
    private readonly IApplicationDbContext _context;
    private readonly ICloudStorageService _cloudStorage;

    public DeleteHealthRecordCommandHandler(IApplicationDbContext context, ICloudStorageService cloudStorage)
    {
        _context = context;
        _cloudStorage = cloudStorage;
    }

    public async Task<ApiResponse<bool>> Handle(DeleteHealthRecordCommand request, CancellationToken cancellationToken)
    {
        var record = await _context.HealthRecords.FindAsync(new object[] { request.RecordId }, cancellationToken);
        if (record == null || record.IsDeleted)
            throw new NotFoundException(nameof(HealthRecord), request.RecordId);

        record.IsDeleted = true;
        record.DeletedAt = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(record.StorageFileName))
        {
            await _cloudStorage.DeleteFileAsync(record.StorageFileName, cancellationToken);
        }

        await _context.SaveChangesAsync(cancellationToken);
        return ApiResponse<bool>.Ok(true, "Record deleted.");
    }
}
