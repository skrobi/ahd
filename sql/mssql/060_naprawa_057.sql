/* PZL-EV – migracja 060: naprawa bazy, w której migrację 057 wykonano w pierwszej wersji (docs/model-danych.md).
   Migracja 057 została po wykonaniu w PZLTEST uzupełniona o DICT_RunStep.Notify oraz CAM_Estimate.ActualStart / ActualFinish;
   baza z numerem 57 w META_SchemaVersion ich nie ma („Invalid column name 'Notify'” – szablony przebiegów, estymacje CAM).
   Skrypt dodaje brakujące kolumny; w bazie z pełną 057 – bez zmian. Skrypt jest idempotentny. Uruchomienie: aplikacja
   (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 060_naprawa_057.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_RunStep]', N'Notify') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_RunStep] ADD Notify BIT NULL;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)CAM_Estimate]', N'ActualStart') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_Estimate] ADD ActualStart DATE NULL;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)CAM_Estimate]', N'ActualFinish') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_Estimate] ADD ActualFinish DATE NULL;
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 60)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (60, N'060_naprawa_057.sql', '0.65.0');
GO
