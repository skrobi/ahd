/* PZL-EV – migracja 063: ACTUALS programu po elementach CES struktury (docs/model-danych.md, rozdz. 5; docs/performance-objectives.md, rozdz. 4.2).
   Do programu należą tylko wiersze ACTUALS, których WBS element jest elementem węzła struktury (wiersz bez WBS elementu – jego
   Project definition); Project definition zapisany w węźle nie wybiera już danych. Program może łączyć kilka projektów CES pod
   węzłami wirtualnymi, a PSP spoza struktury nie liczy się do programu – ekran struktury pokazuje go jako nowy element do decyzji.
   - REP_ProjectCostsByElement, REP_ProjectCasCosts (054), REP_ProjectCosts (044), RUN_PinBalance (043), CAN_LatestImport (037):
     zmieniony tylko zakres wierszy (#elements zamiast #definitions); opis Project definition raportów – jak dotąd.
   - IX_CAN_ActualsBalance_File: także WbsElement (odczyt po plikach bez sięgania do tabeli).
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 063_actuals_po_elementach_struktury.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.index_columns ic
               JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
               WHERE i.name = N'IX_$(Prefix)CAN_ActualsBalance_File' AND i.object_id = OBJECT_ID(N'[$(Schema)].[$(Prefix)CAN_ActualsBalance]')
                 AND COL_NAME(ic.object_id, ic.column_id) = N'WbsElement')
CREATE INDEX [IX_$(Prefix)CAN_ActualsBalance_File] ON [$(Schema)].[$(Prefix)CAN_ActualsBalance] (FileId)
    INCLUDE (WbsElement, FiscalYear, Period, CostElement, CostElementName, Rows, ValueObjCrcy, ValueRepCur, ValueTranCurr)
    WITH (DROP_EXISTING = ON, DATA_COMPRESSION = PAGE);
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

    -- Rodzaj kosztu (Hours / Materials / Other) – słownik efektywny projektu; bez rodzaju – ACWP Other.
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
                    THEN CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END END) AS [Material]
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

CREATE OR ALTER PROCEDURE [$(Schema)].[$(Prefix)REP_ProjectCasCosts]
    @Project VARCHAR(20),
    @AsOf    DATETIMEOFFSET(7) = NULL   -- stan danych: pliki zaimportowane do tej chwili (przypięcie zatwierdzonego przebiegu); NULL – ostatni import
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @message NVARCHAR(400);
    IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_Project] WHERE Code = @Project AND SupersededAt IS NULL)
    BEGIN
        SET @message = N'Nie ma projektu ' + ISNULL(@Project, N'(brak)') + N'.';
        THROW 50013, @message, 1;
    END;

    -- Drzewo nakładki Performance Objectives (finansista grupuje w nim elementy, także w węzłach wirtualnych): każdy węzeł
    -- z korzeniem (najwyższy poziom) – Grouping wiersza kosztu.
    CREATE TABLE #tree (NodeId BIGINT NOT NULL PRIMARY KEY, Name NVARCHAR(400) NOT NULL, ProjectDefinition NVARCHAR(400) NULL,
                        WbsElement NVARCHAR(400) NULL, SortOrder INT NOT NULL, Depth INT NOT NULL, RootName NVARCHAR(400) NOT NULL, RootOrder INT NOT NULL);
    WITH po AS (
        SELECT NodeId, ParentNodeId, SortOrder, Name, ProjectDefinition, WbsElement
        FROM [$(Schema)].[$(Prefix)META_PerformanceObjective] WHERE Project = @Project AND SupersededAt IS NULL),
    tree AS (
        SELECT NodeId, Name AS RootName, SortOrder AS RootOrder, 0 AS Depth FROM po WHERE ParentNodeId IS NULL
        UNION ALL
        SELECT c.NodeId, t.RootName, t.RootOrder, t.Depth + 1 FROM po c JOIN tree t ON c.ParentNodeId = t.NodeId)
    INSERT INTO #tree (NodeId, Name, ProjectDefinition, WbsElement, SortOrder, Depth, RootName, RootOrder)
    SELECT po.NodeId, po.Name, po.ProjectDefinition, po.WbsElement, po.SortOrder, t.Depth, t.RootName, t.RootOrder
    FROM po JOIN tree t ON t.NodeId = po.NodeId
    OPTION (MAXRECURSION 200);

    -- Element WBS nakładki → Grouping (korzeń nad jego węzłem). Do programu należą tylko wiersze ACTUALS elementów struktury:
    -- WBS element, a wiersz bez niego – Project definition (063); #definitions – tylko opis Project definition.
    CREATE TABLE #elements (WbsElement NVARCHAR(400) NOT NULL PRIMARY KEY, Grouping NVARCHAR(400) NOT NULL, GroupingOrder INT NOT NULL);
    INSERT INTO #elements (WbsElement, Grouping, GroupingOrder)
    SELECT WbsElement, MIN(RootName), MIN(RootOrder) FROM #tree WHERE WbsElement IS NOT NULL GROUP BY WbsElement;

    -- Project definition projektu: opis (nazwa elementu = Project definition) i Grouping wierszy, których elementu WBS
    -- nie ma w nakładce (korzeń nad węzłem Project definition albo najpłytszym węzłem z tym Project definition).
    CREATE TABLE #definitions (ProjectDefinition NVARCHAR(400) NOT NULL PRIMARY KEY, Description NVARCHAR(400) NULL, Grouping NVARCHAR(400) NULL,
                               GroupingOrder INT NULL);
    WITH ranked AS (
        SELECT v.Code AS ProjectDefinition, t.Name, t.RootName, t.RootOrder,
               ROW_NUMBER() OVER (PARTITION BY v.Code
                                  ORDER BY CASE WHEN t.WbsElement = v.Code THEN 0 ELSE 1 END, t.Depth, t.SortOrder) AS rn
        FROM #tree t
        CROSS APPLY (VALUES (t.ProjectDefinition), (t.WbsElement)) v(Code)
        WHERE v.Code IS NOT NULL)
    INSERT INTO #definitions (ProjectDefinition, Description, Grouping, GroupingOrder)
    SELECT ProjectDefinition, Name, RootName, RootOrder FROM ranked WHERE rn = 1;


    -- Cost elementy rozliczeniowe – słownik efektywny projektu (043).
    CREATE TABLE #settlement (CostElement NVARCHAR(400) NOT NULL PRIMARY KEY);
    INSERT INTO #settlement (CostElement)
    SELECT c.CostElement
    FROM (SELECT CostElement, IsSettlement,
                 ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
          FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
          WHERE SupersededAt IS NULL AND (Project = @Project OR Project IS NULL)) c
    WHERE c.rn = 1 AND c.IsSettlement = 1;

    -- Ostatni okres w danych: wszystkie najnowsze pliki ACTUALS do @AsOf (jak kolumna okresu REP_ProjectCosts).
    DECLARE @last INT = (
        SELECT MAX(b.FiscalYear * 100 + b.Period)
        FROM [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, @AsOf) f
        JOIN [$(Schema)].[$(Prefix)CAN_ActualsBalance] b ON b.FileId = f.FileId);

    WITH sums AS (
        SELECT COALESCE(e.Grouping, d.Grouping) AS Grouping, COALESCE(e.GroupingOrder, d.GroupingOrder) AS GroupingOrder,
               ISNULL(b.ProjectDefinition, N'') AS ProjectDefinition, ISNULL(b.WbsElement, b.ProjectDefinition) AS WbsElement, b.CostElement,
               b.FiscalYear, b.Period, SUM(b.ValueObjCrcy) AS Amount, MAX(b.CostElementName) AS CostElementName
        FROM [$(Schema)].[$(Prefix)CAN_ActualsBalance] b
        LEFT JOIN #definitions d ON d.ProjectDefinition = b.ProjectDefinition
        JOIN [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, @AsOf) f ON f.FileId = b.FileId
        JOIN #elements e ON e.WbsElement = ISNULL(b.WbsElement, b.ProjectDefinition)
        WHERE NOT (b.CostElement IN (SELECT s.CostElement FROM #settlement s))
          AND NOT EXISTS (
              SELECT 1 FROM [$(Schema)].[$(Prefix)DICT_Exclusion] x
              WHERE x.Project = @Project AND x.SupersededAt IS NULL
                AND (x.CostElement IS NULL OR x.CostElement = b.CostElement)
                AND (x.WbsElement IS NULL OR x.WbsElement = b.WbsElement)
                AND (x.PartnerObject IS NULL OR x.PartnerObject = b.PartnerObject))
        GROUP BY COALESCE(e.Grouping, d.Grouping), COALESCE(e.GroupingOrder, d.GroupingOrder), ISNULL(b.ProjectDefinition, N''),
                 ISNULL(b.WbsElement, b.ProjectDefinition), b.CostElement, b.FiscalYear, b.Period)
    -- Opis i Cost Category: słownik efektywny projektu (zmiany projektu przed globalnym); opis bez wpisu – z danych.
    SELECT s.Grouping, s.GroupingOrder, s.ProjectDefinition, d.Description AS ProjectDefinitionDescription, s.WbsElement,
           s.CostElement, COALESCE(p.Description, g.Description, s.CostElementName) AS CostElementDescription,
           COALESCE(p.CostCategory, g.CostCategory) AS CostGrouping,
           ISNULL(s.FiscalYear, 0) AS FiscalYear, ISNULL(s.Period, 0) AS Period, ISNULL(s.Amount, 0) AS Amount,
           @last / 100 AS LastYear, @last % 100 AS LastPeriod
    FROM sums s
    LEFT JOIN #definitions d ON d.ProjectDefinition = s.ProjectDefinition
    OUTER APPLY (SELECT TOP (1) Description, CostCategory FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
                 WHERE Project = @Project AND SupersededAt IS NULL AND CostElement = s.CostElement) p
    OUTER APPLY (SELECT TOP (1) Description, CostCategory FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
                 WHERE Project IS NULL AND SupersededAt IS NULL AND CostElement = s.CostElement) g
    ORDER BY s.GroupingOrder, s.Grouping, s.ProjectDefinition, s.CostElement, s.WbsElement, s.FiscalYear, s.Period;
END;
GO

CREATE OR ALTER PROCEDURE [$(Schema)].[$(Prefix)REP_ProjectCosts]
    @Project VARCHAR(20),
    @Value   NVARCHAR(64) = N'ValueObjCrcy'   -- pole kwoty ACTUALS (domyślnie waluta obiektu – PLN)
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

    -- Drzewo nakładki Performance Objectives (finansista grupuje w nim elementy, także w węzłach wirtualnych): każdy węzeł
    -- z korzeniem (najwyższy poziom) – Grouping wiersza kosztu.
    CREATE TABLE #tree (NodeId BIGINT NOT NULL PRIMARY KEY, Name NVARCHAR(400) NOT NULL, ProjectDefinition NVARCHAR(400) NULL,
                        WbsElement NVARCHAR(400) NULL, SortOrder INT NOT NULL, Depth INT NOT NULL, RootName NVARCHAR(400) NOT NULL, RootOrder INT NOT NULL);
    WITH po AS (
        SELECT NodeId, ParentNodeId, SortOrder, Name, ProjectDefinition, WbsElement
        FROM [$(Schema)].[$(Prefix)META_PerformanceObjective] WHERE Project = @Project AND SupersededAt IS NULL),
    tree AS (
        SELECT NodeId, Name AS RootName, SortOrder AS RootOrder, 0 AS Depth FROM po WHERE ParentNodeId IS NULL
        UNION ALL
        SELECT c.NodeId, t.RootName, t.RootOrder, t.Depth + 1 FROM po c JOIN tree t ON c.ParentNodeId = t.NodeId)
    INSERT INTO #tree (NodeId, Name, ProjectDefinition, WbsElement, SortOrder, Depth, RootName, RootOrder)
    SELECT po.NodeId, po.Name, po.ProjectDefinition, po.WbsElement, po.SortOrder, t.Depth, t.RootName, t.RootOrder
    FROM po JOIN tree t ON t.NodeId = po.NodeId
    OPTION (MAXRECURSION 200);

    -- Element WBS nakładki → Grouping (korzeń nad jego węzłem). Do programu należą tylko wiersze ACTUALS elementów struktury:
    -- WBS element, a wiersz bez niego – Project definition (063); #definitions – tylko opis Project definition.
    CREATE TABLE #elements (WbsElement NVARCHAR(400) NOT NULL PRIMARY KEY, Grouping NVARCHAR(400) NOT NULL, GroupingOrder INT NOT NULL);
    INSERT INTO #elements (WbsElement, Grouping, GroupingOrder)
    SELECT WbsElement, MIN(RootName), MIN(RootOrder) FROM #tree WHERE WbsElement IS NOT NULL GROUP BY WbsElement;

    -- Project definition projektu: opis (nazwa elementu = Project definition) i Grouping wierszy, których elementu WBS
    -- nie ma w nakładce (korzeń nad węzłem Project definition albo najpłytszym węzłem z tym Project definition).
    CREATE TABLE #definitions (ProjectDefinition NVARCHAR(400) NOT NULL PRIMARY KEY, Description NVARCHAR(400) NULL, Grouping NVARCHAR(400) NULL,
                               GroupingOrder INT NULL);
    WITH ranked AS (
        SELECT v.Code AS ProjectDefinition, t.Name, t.RootName, t.RootOrder,
               ROW_NUMBER() OVER (PARTITION BY v.Code
                                  ORDER BY CASE WHEN t.WbsElement = v.Code THEN 0 ELSE 1 END, t.Depth, t.SortOrder) AS rn
        FROM #tree t
        CROSS APPLY (VALUES (t.ProjectDefinition), (t.WbsElement)) v(Code)
        WHERE v.Code IS NOT NULL)
    INSERT INTO #definitions (ProjectDefinition, Description, Grouping, GroupingOrder)
    SELECT ProjectDefinition, Name, RootName, RootOrder FROM ranked WHERE rn = 1;

    -- Ostatni okres w danych: wszystkie najnowsze pliki ACTUALS (indeks zestawienia po pliku).
    DECLARE @last INT = (
        SELECT MAX(b.FiscalYear * 100 + b.Period)
        FROM [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, NULL) f
        JOIN [$(Schema)].[$(Prefix)CAN_ActualsBalance] b ON b.FileId = f.FileId);

    -- Cost elementy rozliczeniowe – słownik efektywny projektu (zmiana projektu przed globalnym); w raporcie pomijane.
    CREATE TABLE #settlement (CostElement NVARCHAR(400) NOT NULL PRIMARY KEY);
    INSERT INTO #settlement (CostElement)
    SELECT c.CostElement
    FROM (SELECT CostElement, IsSettlement,
                 ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
          FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
          WHERE SupersededAt IS NULL AND (Project = @Project OR Project IS NULL)) c
    WHERE c.rn = 1 AND c.IsSettlement = 1;

    -- Sumy ostatniego importu: Grouping × Project definition × Cost Element × rok × okres, bez wykluczeń projektu i bez
    -- cost elementów rozliczeniowych; Grouping – z elementu WBS wiersza w nakładce, a bez niego – z Project definition.
    CREATE TABLE #sums (Grouping NVARCHAR(400) NULL, GroupingOrder INT NULL, ProjectDefinition NVARCHAR(400) NOT NULL,
                        CostElement NVARCHAR(400) NOT NULL, FiscalYear INT NULL, Period INT NULL,
                        Amount DECIMAL(28,8) NULL, CostElementName NVARCHAR(400) NULL);
    INSERT INTO #sums (Grouping, GroupingOrder, ProjectDefinition, CostElement, FiscalYear, Period, Amount, CostElementName)
    SELECT COALESCE(e.Grouping, d.Grouping), COALESCE(e.GroupingOrder, d.GroupingOrder), ISNULL(b.ProjectDefinition, N''), b.CostElement, b.FiscalYear, b.Period,
           SUM(CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END),
           MAX(b.CostElementName)
    FROM [$(Schema)].[$(Prefix)CAN_ActualsBalance] b
    LEFT JOIN #definitions d ON d.ProjectDefinition = b.ProjectDefinition
    JOIN #elements e ON e.WbsElement = ISNULL(b.WbsElement, b.ProjectDefinition)
    JOIN [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, NULL) f ON f.FileId = b.FileId
    WHERE b.CostElement IS NOT NULL
      AND b.CostElement NOT IN (SELECT s.CostElement FROM #settlement s)
      AND NOT EXISTS (
          SELECT 1 FROM [$(Schema)].[$(Prefix)DICT_Exclusion] x
          WHERE x.Project = @Project AND x.SupersededAt IS NULL
            AND (x.CostElement IS NULL OR x.CostElement = b.CostElement)
            AND (x.WbsElement IS NULL OR x.WbsElement = b.WbsElement)
            AND (x.PartnerObject IS NULL OR x.PartnerObject = b.PartnerObject))
    GROUP BY COALESCE(e.Grouping, d.Grouping), COALESCE(e.GroupingOrder, d.GroupingOrder), ISNULL(b.ProjectDefinition, N''), b.CostElement, b.FiscalYear, b.Period;

    -- Kolumny: ostatni okres w danych, potem lata projektu (od najnowszego).
    DECLARE @lastYear INT = @last / 100, @lastPeriod INT = @last % 100;
    DECLARE @columns NVARCHAR(MAX) = N'';
    IF @last IS NOT NULL
        SET @columns = N', SUM(CASE WHEN s.FiscalYear = ' + CAST(@lastYear AS NVARCHAR(4)) + N' AND s.Period = ' + CAST(@lastPeriod AS NVARCHAR(3))
            + N' THEN s.Amount END) AS ' + QUOTENAME(N'Period ' + RIGHT(N'0' + CAST(@lastPeriod AS NVARCHAR(3)), 2) + N'/' + CAST(@lastYear AS NVARCHAR(4)));
    SELECT @columns += N', SUM(CASE WHEN s.FiscalYear = ' + CAST(y.FiscalYear AS NVARCHAR(4)) + N' THEN s.Amount END) AS ' + QUOTENAME(CAST(y.FiscalYear AS NVARCHAR(4)))
    FROM (SELECT DISTINCT FiscalYear FROM #sums WHERE FiscalYear IS NOT NULL) y
    ORDER BY y.FiscalYear DESC;

    -- Opis i Cost Category: słownik efektywny projektu (zmiany projektu przed globalnym); opis bez wpisu – z danych.
    DECLARE @sql NVARCHAR(MAX) = N'
        SELECT s.Grouping AS [Grouping], s.ProjectDefinition AS [Project definition], d.Description AS [Project definition description],
               s.CostElement AS [Cost Element], COALESCE(MAX(p.Description), MAX(g.Description), MAX(s.CostElementName)) AS [Cost Elem. Descr.],
               COALESCE(MAX(p.CostCategory), MAX(g.CostCategory)) AS [Cost grouping]' + @columns + N'
        FROM #sums s
        LEFT JOIN #definitions d ON d.ProjectDefinition = s.ProjectDefinition
        LEFT JOIN [$(Schema)].[$(Prefix)DICT_CostCategory] p ON p.Project = @Project AND p.SupersededAt IS NULL AND p.CostElement = s.CostElement
        LEFT JOIN [$(Schema)].[$(Prefix)DICT_CostCategory] g ON g.Project IS NULL AND g.SupersededAt IS NULL AND g.CostElement = s.CostElement
        GROUP BY s.GroupingOrder, s.Grouping, s.ProjectDefinition, d.Description, s.CostElement
        ORDER BY s.GroupingOrder, s.Grouping, s.ProjectDefinition, s.CostElement;';
    EXEC sp_executesql @sql, N'@Project VARCHAR(20)', @Project = @Project;
END;
GO

CREATE OR ALTER PROCEDURE [$(Schema)].[$(Prefix)RUN_PinBalance]
    @Project VARCHAR(20),
    @PinId   BIGINT,
    @Value   NVARCHAR(64) = N'ValueObjCrcy'   -- pole kwoty ACTUALS (słownik „Parametry projektu”)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @message NVARCHAR(400);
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

    CREATE TABLE #settlement (CostElement NVARCHAR(400) NOT NULL PRIMARY KEY);
    INSERT INTO #settlement (CostElement)
    SELECT c.CostElement
    FROM (SELECT CostElement, IsSettlement,
                 ROW_NUMBER() OVER (PARTITION BY CostElement ORDER BY CASE WHEN Project IS NULL THEN 1 ELSE 0 END) AS rn
          FROM [$(Schema)].[$(Prefix)DICT_CostCategory]
          WHERE SupersededAt IS NULL AND (Project = @Project OR Project IS NULL)) c
    WHERE c.rn = 1 AND c.IsSettlement = 1;

    DELETE FROM [$(Schema)].[$(Prefix)RUN_Balance] WHERE PinId = @PinId;
    UPDATE [$(Schema)].[$(Prefix)META_RunPin] SET AmountField = @Value WHERE PinId = @PinId;
    -- Waluta – pole waluty kwoty @Value.
    INSERT INTO [$(Schema)].[$(Prefix)RUN_Balance] (PinId, WbsElement, CostElement, FiscalYear, Period, IsSettlement, Currency, Rows, Amount, LastCreatedOn)
    SELECT @PinId, x.WbsElement, x.CostElement, x.FiscalYear, x.Period, x.IsSettlement, x.Currency, SUM(x.Rows), SUM(x.Amount), MAX(x.CreatedOn)
    FROM (
        SELECT ISNULL(b.WbsElement, N'') AS WbsElement, ISNULL(b.CostElement, N'') AS CostElement,
               ISNULL(b.FiscalYear, 0) AS FiscalYear, ISNULL(b.Period, 0) AS Period,
               CAST(CASE WHEN b.CostElement IN (SELECT s.CostElement FROM #settlement s) THEN 1 ELSE 0 END AS BIT) AS IsSettlement,
               ISNULL(CASE @Value WHEN N'ValueRepCur' THEN b.ReportCurrency ELSE b.ObjectCurrency END, N'')
                   AS Currency,
               ISNULL(CASE @Value WHEN N'ValueRepCur' THEN b.ValueRepCur ELSE b.ValueObjCrcy END, 0) AS Amount,
               b.Rows, b.LastCreatedOn AS CreatedOn
        FROM [$(Schema)].[$(Prefix)CAN_ActualsBalance] b
        JOIN [$(Schema)].[$(Prefix)CAN_LatestFiles]('ACTUALS', NULL, NULL) f ON f.FileId = b.FileId
        JOIN #elements e ON e.Code = ISNULL(b.WbsElement, b.ProjectDefinition)) x
    GROUP BY x.WbsElement, x.CostElement, x.FiscalYear, x.Period, x.IsSettlement, x.Currency;
END;
GO

CREATE OR ALTER PROCEDURE [$(Schema)].[$(Prefix)CAN_LatestImport]
    @Parser     VARCHAR(30),
    @SourceCode VARCHAR(60)       = NULL,
    @AsOf       DATETIMEOFFSET(7) = NULL,
    @Project    VARCHAR(20)       = NULL   -- projekt PZL-EV: tylko wiersze elementów CES jego struktury (063)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @parserId BIGINT, @fields NVARCHAR(MAX), @message NVARCHAR(400);
    SELECT @parserId = ParserId, @fields = Fields
    FROM [$(Schema)].[$(Prefix)META_Parser]
    WHERE SupersededAt IS NULL AND Code = @Parser;
    IF @parserId IS NULL
    BEGIN
        SET @message = N'Nie ma parsera ' + ISNULL(@Parser, N'(brak)') + N'.';
        THROW 50011, @message, 1;
    END;

    -- Projekt PZL-EV: elementy CES jego struktury (WBS element węzłów, bieżące wersje); filtr po polu WbsElement parsera,
    -- a wiersz bez niego – po ProjectDefinition (063).
    DECLARE @projectSlot VARCHAR(3), @wbsSlot VARCHAR(3), @files NVARCHAR(MAX);
    CREATE TABLE #elements (Code NVARCHAR(400) NOT NULL PRIMARY KEY);
    IF @Project IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_Project] WHERE Code = @Project AND SupersededAt IS NULL)
        BEGIN
            SET @message = N'Nie ma projektu ' + @Project + N'.';
            THROW 50013, @message, 1;
        END;
        SELECT @projectSlot = x.Slot
        FROM OPENJSON(@fields) WITH (Field NVARCHAR(64) '$.Field', Slot VARCHAR(3) '$.Slot') x
        WHERE x.Field = N'ProjectDefinition' AND x.Slot LIKE '[TL][0-9][0-9]';
        SELECT @wbsSlot = x.Slot
        FROM OPENJSON(@fields) WITH (Field NVARCHAR(64) '$.Field', Slot VARCHAR(3) '$.Slot') x
        WHERE x.Field = N'WbsElement' AND x.Slot LIKE '[TL][0-9][0-9]';
        IF @projectSlot IS NULL
        BEGIN
            SET @message = N'Parser ' + @Parser + N' nie ma pola ProjectDefinition – nie można filtrować po projekcie.';
            THROW 50012, @message, 1;
        END;
        INSERT INTO #elements (Code)
        SELECT DISTINCT po.WbsElement
        FROM [$(Schema)].[$(Prefix)META_PerformanceObjective] po
        WHERE po.Project = @Project AND po.SupersededAt IS NULL AND po.WbsElement IS NOT NULL;
        -- ACTUALS: tylko najnowsze pliki z elementami projektu (zestawienie) – lista stała w zapytaniu, serwer
        -- czyta tylko rowgroupy tych plików (bez pozostałych plików i starszych wersji).
        IF @Parser = 'ACTUALS'
            SET @files = ISNULL((
                SELECT STRING_AGG(CAST(f.FileId AS NVARCHAR(MAX)), N',')
                FROM [$(Schema)].[$(Prefix)CAN_LatestFiles](@Parser, @SourceCode, @AsOf) f
                WHERE EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)CAN_ActualsBalance] b
                              JOIN #elements e ON e.Code = ISNULL(b.WbsElement, b.ProjectDefinition)
                              WHERE b.FileId = f.FileId)), N'-1');
    END;

    -- Pola bieżącej wersji parsera ze slotem, w kolejności parsera: r.<slot> AS [<pole>]
    DECLARE @list NVARCHAR(MAX) = (
        SELECT N', r.' + QUOTENAME(x.Slot) + N' AS ' + QUOTENAME(x.Field)
        FROM OPENJSON(@fields) j
        CROSS APPLY OPENJSON(j.value) WITH (Field NVARCHAR(64) '$.Field', Slot VARCHAR(3) '$.Slot') x
        WHERE x.Slot LIKE '[TLNID][0-9][0-9]' AND COL_LENGTH(N'[$(Schema)].[$(Prefix)CAN_Row]', x.Slot) IS NOT NULL
        ORDER BY CAST(j.[key] AS INT)
        FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)');

    DECLARE @sql NVARCHAR(MAX) = N'
        SELECT f.SourceCode, f.Location, f.FileName, f.ModifiedAt, f.ImportedAt, f.BatchId, r.FileId, r.RowNumber, r.ParserVersion'
        + ISNULL(@list, N'') + N'
        FROM [$(Schema)].[$(Prefix)CAN_LatestFiles](@Parser, @SourceCode, @AsOf) f
        JOIN [$(Schema)].[$(Prefix)CAN_Row] r ON r.FileId = f.FileId AND r.ParserId = @parserId'
        + CASE WHEN @projectSlot IS NULL THEN N'' ELSE N' WHERE '
            + CASE WHEN @wbsSlot IS NULL THEN N'r.' + QUOTENAME(@projectSlot) ELSE N'ISNULL(r.' + QUOTENAME(@wbsSlot) + N', r.' + QUOTENAME(@projectSlot) + N')' END
            + N' IN (SELECT e.Code FROM #elements e)' END
        + CASE WHEN @files IS NULL THEN N'' ELSE N' AND r.FileId IN (' + @files + N')' END + N';';

    EXEC sp_executesql @sql,
        N'@Parser VARCHAR(30), @SourceCode VARCHAR(60), @AsOf DATETIMEOFFSET(7), @parserId BIGINT',
        @Parser = @Parser, @SourceCode = @SourceCode, @AsOf = @AsOf, @parserId = @parserId;
END;
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 63)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (63, N'063_actuals_po_elementach_struktury.sql', '0.67.0');
GO
