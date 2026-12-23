using MediFamily.Application.Common.Interfaces;
using MediFamily.Application.Features.Analytics;
using MediFamily.Application.Features.Doses;
using MediFamily.Domain.Entities;
using MediFamily.Domain.Enums;
using MediFamily.Domain.Exceptions;
using MediFamily.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MediFamily.Tests;

public class CoreWorkflowTests
{
    private class MockCurrentUserService : ICurrentUserService
    {
        public Guid? UserId { get; set; } = Guid.NewGuid();
        public string? UserEmail { get; set; } = "test@medifamily.app";
        public bool IsAuthenticated => true;
    }

    private class MockDateTimeProvider : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
        public DateTime TodayUtc => DateTime.UtcNow.Date;
    }

    private class MockPushNotificationService : IPushNotificationService
    {
        public List<(string token, string title)> SentNotifications { get; } = new();

        public Task<bool> SendPushNotificationAsync(
            string deviceToken, string title, string body, IDictionary<string, string>? data = null, CancellationToken cancellationToken = default)
        {
            SentNotifications.Add((deviceToken, title));
            return Task.FromResult(true);
        }

        public Task<int> SendBatchNotificationAsync(
            IEnumerable<string> deviceTokens, string title, string body, IDictionary<string, string>? data = null, CancellationToken cancellationToken = default)
        {
            foreach (var token in deviceTokens)
            {
                SentNotifications.Add((token, title));
            }
            return Task.FromResult(deviceTokens.Count());
        }
    }

    private ApplicationDbContext CreateInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options, new MockCurrentUserService(), new MockDateTimeProvider());
    }

    [Fact]
    public void Medication_DeductStock_ShouldDecrementStock_WhenSufficient()
    {
        // Arrange
        var med = new Medication
        {
            Name = "Metformin",
            CurrentStock = 10,
            LowStockThreshold = 5
        };

        // Act
        med.DeductStock(1);

        // Assert
        Assert.Equal(9, med.CurrentStock);
        Assert.False(med.IsLowStock);
    }

    [Fact]
    public void Medication_DeductStock_ShouldThrowInsufficientStockException_WhenStockZero()
    {
        // Arrange
        var med = new Medication
        {
            Name = "Metformin",
            CurrentStock = 0,
            LowStockThreshold = 5
        };

        // Act & Assert
        Assert.Throws<InsufficientStockException>(() => med.DeductStock(1));
    }

    [Fact]
    public async Task ConfirmDoseCommand_ShouldAtomicallyDecrementStock_AndTriggerLowStockAlert()
    {
        // Arrange
        using var context = CreateInMemoryDbContext();
        var pushService = new MockPushNotificationService();
        var currentUser = new MockCurrentUserService();

        var caregiver = new User
        {
            FullName = "Sarah Jenkins",
            Email = "sarah@medifamily.app",
            FcmDeviceToken = "mock_fcm_token_123"
        };
        context.Users.Add(caregiver);

        var group = new FamilyGroup { Name = "Jenkins Circle" };
        context.FamilyGroups.Add(group);

        var memberCaregiver = new FamilyMember
        {
            FamilyGroup = group,
            User = caregiver,
            DisplayName = "Sarah",
            Role = FamilyRole.Caregiver
        };
        context.FamilyMembers.Add(memberCaregiver);

        var patient = new FamilyMember
        {
            FamilyGroup = group,
            DisplayName = "Grandpa George",
            Role = FamilyRole.Member
        };
        context.FamilyMembers.Add(patient);

        var med = new Medication
        {
            FamilyMember = patient,
            Name = "Lisinopril",
            DosageStrength = "10mg",
            CurrentStock = 5,
            LowStockThreshold = 5 // Deducting 1 makes current stock 4 (<= 5, low stock!)
        };
        context.Medications.Add(med);

        var dose = new DoseLog
        {
            Medication = med,
            FamilyMember = patient,
            ScheduledTime = DateTime.UtcNow,
            Status = DoseStatus.Pending
        };
        context.DoseLogs.Add(dose);

        await context.SaveChangesAsync();

        var handler = new ConfirmDoseCommandHandler(context, currentUser, pushService);

        // Act
        var result = await handler.Handle(new ConfirmDoseCommand(dose.Id, caregiver.Id, DateTime.UtcNow), CancellationToken.None);

        // Assert
        Assert.True(result.Success);
        Assert.Equal(DoseStatus.Taken, result.Data!.Status);
        Assert.Equal(4, med.CurrentStock);
        Assert.True(med.IsLowStock);

        // Verify low stock notification log was created
        var notifications = await context.NotificationLogs.ToListAsync();
        Assert.Single(notifications);
        Assert.Equal(NotificationType.LowStock, notifications[0].Type);
        Assert.Contains("Low Stock Alert", notifications[0].Title);

        // Verify push notification service was invoked
        Assert.Single(pushService.SentNotifications);
        Assert.Equal("mock_fcm_token_123", pushService.SentNotifications[0].token);
    }

    [Fact]
    public async Task AdherenceAnalytics_ShouldCalculateAccurateMetrics()
    {
        // Arrange
        using var context = CreateInMemoryDbContext();

        var group = new FamilyGroup { Name = "Jenkins Circle" };
        var patient = new FamilyMember
        {
            FamilyGroup = group,
            DisplayName = "Grandpa George",
            Role = FamilyRole.Member
        };
        context.FamilyGroups.Add(group);
        context.FamilyMembers.Add(patient);

        var med = new Medication
        {
            FamilyMember = patient,
            Name = "Metformin",
            DosageStrength = "500mg"
        };
        context.Medications.Add(med);

        var today = DateTime.UtcNow.Date;

        // 3 Taken doses, 1 Missed dose (75% adherence)
        context.DoseLogs.AddRange(
            new DoseLog { FamilyMember = patient, Medication = med, ScheduledTime = today.AddDays(-2), Status = DoseStatus.Taken },
            new DoseLog { FamilyMember = patient, Medication = med, ScheduledTime = today.AddDays(-1), Status = DoseStatus.Taken },
            new DoseLog { FamilyMember = patient, Medication = med, ScheduledTime = today, Status = DoseStatus.Taken },
            new DoseLog { FamilyMember = patient, Medication = med, ScheduledTime = today.AddDays(-3), Status = DoseStatus.Missed }
        );

        await context.SaveChangesAsync();

        var handler = new GetAdherenceAnalyticsQueryHandler(context);

        // Act
        var report = await handler.Handle(new GetAdherenceAnalyticsQuery(patient.Id, "7d"), CancellationToken.None);

        // Assert
        Assert.True(report.Success);
        Assert.Equal(4, report.Data!.TotalDoses);
        Assert.Equal(3, report.Data.TakenCount);
        Assert.Equal(1, report.Data.MissedCount);
        Assert.Equal(75.0, report.Data.OverallAdherencePercentage);
        Assert.NotEmpty(report.Data.DailyBreakdown);
    }
}
