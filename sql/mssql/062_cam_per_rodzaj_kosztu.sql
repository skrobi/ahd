/* PZL-EV – migracja 062: CAM per rodzaj kosztu i estymacja dzielona (docs/slowniki.md, rozdz. 3; docs/funkcjonalnosc.md, moduł CAM).
   - DICT_WpCam: CamHours, CamMaterials, CamOther – CAM rodzaju kosztu WP (Hours / Materials / Other, jak „Rodzaj kosztu” słownika
     Cost Category); puste – CAM główny (kolumna CAM).
   - DICT_ScheduleBudget.EtcOther – ETC OTHER: inne koszty do poniesienia (waluta programu) – część ETC Cost i EAC.
   - CAM_EstimateLine.Kind: także 'O' – wiersz lat innych kosztów.
   - CAM_Estimate: estymacja WP w cyklu osobno dla każdego CAM-a (klucz Project, Wp, Cycle, Cam) – każdy CAM estymuje swoje rodzaje kosztu.
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 062_cam_per_rodzaj_kosztu.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_WpCam]', N'CamHours') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_WpCam] ADD CamHours NVARCHAR(128) NULL;
GO
IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_WpCam]', N'CamMaterials') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_WpCam] ADD CamMaterials NVARCHAR(128) NULL;
GO
IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_WpCam]', N'CamOther') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_WpCam] ADD CamOther NVARCHAR(128) NULL;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_ScheduleBudget]', N'EtcOther') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_ScheduleBudget] ADD EtcOther DECIMAL(28,8) NULL;
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_$(Prefix)CAM_EstimateLine_Kind'
           AND parent_object_id = OBJECT_ID(N'[$(Schema)].[$(Prefix)CAM_EstimateLine]') AND definition NOT LIKE N'%''O''%')
BEGIN
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_EstimateLine] DROP CONSTRAINT [CK_$(Prefix)CAM_EstimateLine_Kind];
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_EstimateLine] ADD CONSTRAINT [CK_$(Prefix)CAM_EstimateLine_Kind] CHECK (Kind IN ('H', 'M', 'O'));
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
               JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
               WHERE i.name = N'UQ_$(Prefix)CAM_Estimate_Cycle' AND i.object_id = OBJECT_ID(N'[$(Schema)].[$(Prefix)CAM_Estimate]') AND c.name = N'Cam')
BEGIN
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_Estimate] DROP CONSTRAINT [UQ_$(Prefix)CAM_Estimate_Cycle];
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_Estimate] ADD CONSTRAINT [UQ_$(Prefix)CAM_Estimate_Cycle] UNIQUE (Project, Wp, Cycle, Cam);
END
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 62)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (62, N'062_cam_per_rodzaj_kosztu.sql', '0.67.0');
GO
