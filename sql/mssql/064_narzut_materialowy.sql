/* PZL-EV – migracja 064: rodzaj kosztu Materials Overhead (narzut materiałowy) – czwarty rodzaj obok Hours / Materials / Other
   (docs/slowniki.md, rozdz. 2–3; docs/performance-objectives.md, rozdz. 4.2; docs/funkcjonalnosc.md, moduł CAM).
   - DICT_CostCategory.CostKind: także 'Materials Overhead' (bez zmiany kolumny).
   - REP_ProjectCostsByElement: kolumna MaterialOverhead – ACWP Materials Overhead struktury.
   - DICT_WpCam.CamMaterialOverhead – CAM Materials Overhead („WP i CAM”; puste – CAM główny).
   - DICT_ScheduleBudget.EtcMaterialOverhead – ETC MATERIAL OVERHEAD (część ETC Cost i EAC).
   - CAM_EstimateLine.Kind: także 'V' – wiersz lat narzutu materiałowego.
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 064_narzut_materialowy.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_WpCam]', N'CamMaterialOverhead') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_WpCam] ADD CamMaterialOverhead NVARCHAR(128) NULL;
GO

IF COL_LENGTH(N'[$(Schema)].[$(Prefix)DICT_ScheduleBudget]', N'EtcMaterialOverhead') IS NULL
    ALTER TABLE [$(Schema)].[$(Prefix)DICT_ScheduleBudget] ADD EtcMaterialOverhead DECIMAL(28,8) NULL;
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_$(Prefix)CAM_EstimateLine_Kind'
           AND parent_object_id = OBJECT_ID(N'[$(Schema)].[$(Prefix)CAM_EstimateLine]') AND definition NOT LIKE N'%''V''%')
BEGIN
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_EstimateLine] DROP CONSTRAINT [CK_$(Prefix)CAM_EstimateLine_Kind];
    ALTER TABLE [$(Schema)].[$(Prefix)CAM_EstimateLine] ADD CONSTRAINT [CK_$(Prefix)CAM_EstimateLine_Kind] CHECK (Kind IN ('H', 'M', 'V', 'O'));
END
GO

CREATE OR ALTER PROCEDURE [$(Schema)].[$(Prefix)REP_ProjectCostsByElement]
    @Project VARCHAR(20),
    @Value   NVARCHAR(64) = N'ValueObjCrcy',  -- pole kwoty ACTUALS (ValueObjCrcy – waluta obiektu, ValueRepCur – waluta raportu)
    @Hours   NVARCHAR(64) = NULL,             -- pole godzin (TotalQuantity – Actual DLH); NULL – kolumna Hours pusta
    @AsOf    DATETIMEOFFSET(7) = NULL         -- stan danych: pliki zaimportowane do tej chwili (przypięcie zatwierdzonego przebiegu); NULL – ostatni import
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @message NVARCHAR(400);
    IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_Project] WHERE Code = @Project AND SupersededAt IS NULL)
    BEGIN
        SET @message = N'Nie ma projektu ' + ISNULL(@Project, N'(brak)') + N'.';
        THROW 50013, @message, 1;
    END;
    IF @Value IS NULL OR @Value NOT IN (N'ValueObjCrcy', N'ValueRepCur')
    BEGIN
        SET @message = N'Parser ACTUALS nie ma pola kwoty ' + ISNULL(@Value, N'(brak)') + N' (ValueObjCrcy albo ValueRepCur; waluta transakcji nie jest zestawem walutowym).';
        THROW 50014, @message, 1;
    END;

    -- Elementy CES programu: WBS element węzłów struktury (063).
    CREATE TABLE #elements (Code NVARCHAR(400) NOT NULL PRIMARY KEY);
    INSERT INTO #elements (Code)
    SELECT DISTINCT po.WbsElement
    FROM [$(Schema)].[$(Prefix)META_PerformanceObjective] po
    WHERE po.Project = @Project AND po.SupersededAt IS NULL AND po.WbsElement IS NOT NULL;

    -- Cost elementy rozliczeniowe – słownik efektywny projektu (zmiana projektu przed globalnym).
    CREATE TABLE #settlement (CostElement NVARCHAR(400) NOT NULL PRIMARY KEY);
    INSERT INTO #settlement (CostElement)
    SELECT c.CostElement
    FROM (SELECT CostElement, IsSettlement,
                 ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
          FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
          WHERE SupersededAt IS NULL AND (Project = @Project OR Project IS NULL)) c
    WHERE c.rn = 1 AND c.IsSettlement = 1;

    -- Rodzaj kosztu (Hours / Materials / Materials Overhead / Other) – słownik efektywny projektu; bez rodzaju – ACWP Other.
    CREATE TABLE #kind (CostElement NVARCHAR(400) NOT NULL PRIMARY KEY, CostKind NVARCHAR(20) NOT NULL);
    INSERT INTO #kind (CostElement, CostKind)
    SELECT c.CostElement, c.CostKind
    FROM (SELECT CostElement, CostKind,
                 ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
          FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
          WHERE SupersededAt IS NULL AND (Project = @Project OR Project IS NULL)) c
    WHERE c.rn = 1 AND c.CostKind IS NOT NULL;

    SELECT ISNULL(b.WbsElement, b.ProjectDefinition) AS [WbsElement],
           SUM(CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END) AS [Amount],
           SUM(b.Rows) AS [Rows],
           SUM(CASE WHEN @Hours = N'TotalQuantity' THEN b.TotalQuantity END) AS [Hours],
           SUM(CASE WHEN k.CostKind = N'Hours'
                    THEN CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END END) AS [Labor],
           SUM(CASE WHEN k.CostKind = N'Materials'
                    THEN CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END END) AS [Material],
           SUM(CASE WHEN k.CostKind = N'Materials Overhead'
                    THEN CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END END) AS [MaterialOverhead]
    FROM [$(Schema)].[$(Prefix)CAN_ActualsBalance] b
    JOIN [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, @AsOf) f ON f.FileId = b.FileId
    JOIN #elements e ON e.Code = ISNULL(b.WbsElement, b.ProjectDefinition)
    LEFT JOIN #kind k ON k.CostElement = b.CostElement
    WHERE NOT (b.CostElement IN (SELECT s.CostElement FROM #settlement s))
      AND NOT EXISTS (
          SELECT 1 FROM [$(Schema)].[$(Prefix)DICT_Exclusion] x
          WHERE x.Project = @Project AND x.SupersededAt IS NULL
            AND (x.CostElement IS NULL OR x.CostElement = b.CostElement)
            AND (x.WbsElement IS NULL OR x.WbsElement = b.WbsElement)
            AND (x.PartnerObject IS NULL OR x.PartnerObject = b.PartnerObject))
    GROUP BY ISNULL(b.WbsElement, b.ProjectDefinition)
    ORDER BY 1;
END;
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 64)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (64, N'064_narzut_materialowy.sql', '0.68.0');
GO
