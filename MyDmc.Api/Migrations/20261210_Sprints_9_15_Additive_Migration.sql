-- Additive Non-Destructive Schema Migration for Sprints 9–15 (Issue #63 / #158)
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'ExternalBookingReference' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [ExternalBookingReference] nvarchar(120) NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'PartnerOrderId' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [PartnerOrderId] nvarchar(120) NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'RateHawkStatus' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [RateHawkStatus] nvarchar(40) NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'FreeCancellationDeadlineUtc' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [FreeCancellationDeadlineUtc] datetime2 NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'VoucherUrl' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [VoucherUrl] nvarchar(500) NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'LinkedApMilestoneId' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [LinkedApMilestoneId] int NULL;
GO
IF NOT EXISTS (SELECT * FROM sys.columns WHERE Name = N'IsHardBooked' AND Object_ID = Object_ID(N'TourServices'))
    ALTER TABLE [TourServices] ADD [IsHardBooked] bit NOT NULL DEFAULT 0;
GO
