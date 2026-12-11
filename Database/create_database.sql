/* ==========================================================================
   Camera Monitor - tạo cơ sở dữ liệu và các bảng (SQL Server)
   Chạy trong SSMS / Azure Data Studio / sqlcmd bằng tài khoản có quyền tạo database.
   An toàn khi chạy lại: nếu bảng đã có thì bỏ qua, không xoá dữ liệu.
   Tài khoản quản trị đầu tiên do ứng dụng tự tạo khi chạy lần đầu (mục SeedAdmin trong appsettings.json).
   ========================================================================== */
IF DB_ID(N'CameraMonitor') IS NULL CREATE DATABASE [CameraMonitor];
GO
USE [CameraMonitor];
GO
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL
BEGIN
    PRINT N'Các bảng đã tồn tại - bỏ qua.';
    SET NOEXEC ON;
END
GO

CREATE TABLE [AlertRecipients] (
    [Id] int NOT NULL IDENTITY,
    [Email] nvarchar(200) NOT NULL,
    [Name] nvarchar(100) NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_AlertRecipients] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [AlertSettings] (
    [Id] int NOT NULL,
    [MaxMailsPerIncident] int NOT NULL,
    [ResendIntervalDays] int NOT NULL,
    [SendTimes] nvarchar(200) NULL,
    [NotifyImmediately] bit NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_AlertSettings] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Factories] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(150) NOT NULL,
    [Address] nvarchar(300) NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_Factories] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [MailSettings] (
    [Id] int NOT NULL,
    [Host] nvarchar(200) NOT NULL,
    [Port] int NOT NULL,
    [EnableSsl] bit NOT NULL,
    [Username] nvarchar(200) NULL,
    [PasswordProtected] nvarchar(max) NULL,
    [FromAddress] nvarchar(200) NOT NULL,
    [FromName] nvarchar(100) NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_MailSettings] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [MailTemplates] (
    [Id] int NOT NULL,
    [Subject] nvarchar(300) NULL,
    [Heading] nvarchar(200) NULL,
    [Intro] nvarchar(2000) NULL,
    [Footer] nvarchar(2000) NULL,
    [ButtonText] nvarchar(100) NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_MailTemplates] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [MonitorSettings] (
    [Id] int NOT NULL,
    [IntervalMinutes] int NOT NULL,
    [ConfirmFailures] int NOT NULL,
    [UpdatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_MonitorSettings] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [NotificationLogs] (
    [Id] int NOT NULL IDENTITY,
    [SentAt] datetime2 NOT NULL,
    [Kind] nvarchar(50) NOT NULL,
    [Subject] nvarchar(300) NOT NULL,
    [Recipients] nvarchar(2000) NOT NULL,
    [Success] bit NOT NULL,
    [Error] nvarchar(1000) NULL,
    CONSTRAINT [PK_NotificationLogs] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Users] (
    [Id] int NOT NULL IDENTITY,
    [Username] nvarchar(50) NOT NULL,
    [FullName] nvarchar(100) NOT NULL,
    [PasswordHash] nvarchar(300) NOT NULL,
    [Role] int NOT NULL,
    [IsActive] bit NOT NULL,
    [MustChangePassword] bit NOT NULL,
    [TempPasswordProtected] nvarchar(500) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [LastLoginAt] datetime2 NULL,
    CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Nvrs] (
    [Id] int NOT NULL IDENTITY,
    [FactoryId] int NOT NULL,
    [Name] nvarchar(150) NOT NULL,
    [Type] int NOT NULL,
    [Host] nvarchar(200) NOT NULL,
    [Port] int NULL,
    [UseHttps] bit NOT NULL,
    [Username] nvarchar(100) NULL,
    [PasswordProtected] nvarchar(1000) NULL,
    [MonitoringEnabled] bit NOT NULL,
    [Status] int NOT NULL,
    [FailCount] int NOT NULL,
    [LastCheckedAt] datetime2 NULL,
    [LastStatusChangeAt] datetime2 NULL,
    [LastError] nvarchar(500) NULL,
    [LastNotifiedAt] datetime2 NULL,
    [NotifyCount] int NOT NULL,
    CONSTRAINT [PK_Nvrs] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Nvrs_Factories_FactoryId] FOREIGN KEY ([FactoryId]) REFERENCES [Factories] ([Id]) ON DELETE NO ACTION
);
GO


CREATE TABLE [Cameras] (
    [Id] int NOT NULL IDENTITY,
    [NvrId] int NOT NULL,
    [ChannelKey] nvarchar(100) NULL,
    [Name] nvarchar(200) NOT NULL,
    [IpAddress] nvarchar(100) NULL,
    [Port] int NULL,
    [IsActive] bit NOT NULL,
    [Status] int NOT NULL,
    [FailCount] int NOT NULL,
    [FirstFailAt] datetime2 NULL,
    [LastCheckedAt] datetime2 NULL,
    [LastStatusChangeAt] datetime2 NULL,
    CONSTRAINT [PK_Cameras] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Cameras_Nvrs_NvrId] FOREIGN KEY ([NvrId]) REFERENCES [Nvrs] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [Incidents] (
    [Id] int NOT NULL IDENTITY,
    [CameraId] int NOT NULL,
    [StartedAt] datetime2 NOT NULL,
    [ResolvedAt] datetime2 NULL,
    [LastNotifiedAt] datetime2 NULL,
    [NotifyCount] int NOT NULL,
    CONSTRAINT [PK_Incidents] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Incidents_Cameras_CameraId] FOREIGN KEY ([CameraId]) REFERENCES [Cameras] ([Id]) ON DELETE CASCADE
);
GO


CREATE UNIQUE INDEX [IX_AlertRecipients_Email] ON [AlertRecipients] ([Email]);
GO


CREATE INDEX [IX_Cameras_NvrId] ON [Cameras] ([NvrId]);
GO


CREATE INDEX [IX_Incidents_CameraId_ResolvedAt] ON [Incidents] ([CameraId], [ResolvedAt]);
GO


CREATE INDEX [IX_Incidents_StartedAt] ON [Incidents] ([StartedAt]);
GO


CREATE INDEX [IX_NotificationLogs_SentAt] ON [NotificationLogs] ([SentAt]);
GO


CREATE INDEX [IX_Nvrs_FactoryId] ON [Nvrs] ([FactoryId]);
GO


CREATE UNIQUE INDEX [IX_Users_Username] ON [Users] ([Username]);
GO



GO
SET NOEXEC OFF;
GO
PRINT N'Hoàn tất.';
