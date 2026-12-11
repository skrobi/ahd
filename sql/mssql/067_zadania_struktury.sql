/* PZL-EV – migracja 067: Zadania (Tasks) pod węzłami struktury (docs/performance-objectives.md, rozdz. 4.2b).
   - META_StructureTask: zadania pod węzłem nakładki Performance Objectives (ParentNodeId – NodeId węzła) albo pod wierszem P1S
     (ParentP1s – kod elementu P1S); dokładnie jeden rodzic. Waga (suma wag zadań pod jednym rodzicem = 100 – kontrola w aplikacji
     przy „Zapisz strukturę”), % Complete 0–100, daty baseline / actual opcjonalne. Status (Planned / InProgress / Completed)
     wyliczany z % Complete – nie zapisywany.
   - Historia jak w META_PerformanceObjective: TaskId z sekwencji META_LogicalId, kolejne wersje (Version), bieżąca –
     SupersededAt IS NULL. Zapis razem z nakładką („Zapisz strukturę”, jedna transakcja); usunięcie węzła nakładki zamyka zadania pod nim.
   - Tylko wyświetlanie (kolumna „% Complete (Tasks)” na wierszu rodzica): tabela nie jest czytana przez przebieg ani procedury EVM.
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 067_zadania_struktury.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'[$(Schema)].[$(Prefix)META_StructureTask]') IS NULL
CREATE TABLE [$(Schema)].[$(Prefix)META_StructureTask] (
    Id               BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_$(Prefix)META_StructureTask] PRIMARY KEY,
    TaskId           BIGINT            NOT NULL,
    Version          INT               NOT NULL,
    Project          VARCHAR(20)       NOT NULL,   -- kod programu
    ParentNodeId     BIGINT            NULL,       -- węzeł nakładki (META_PerformanceObjective.NodeId)
    ParentP1s        NVARCHAR(200)     NULL,       -- albo element P1S (kod)
    SortOrder        INT               NOT NULL,
    Name             NVARCHAR(400)     NOT NULL,
    Weight           DECIMAL(9,4)      NOT NULL,
    PercentComplete  DECIMAL(9,4)      NOT NULL CONSTRAINT [DF_$(Prefix)META_StructureTask_Percent] DEFAULT 0,
    BaselineStart    DATE              NULL,
    BaselineFinish   DATE              NULL,
    ActualStart      DATE              NULL,
    ActualFinish     DATE              NULL,
    RecordedAt       DATETIMEOFFSET(7) NOT NULL,
    RecordedBy       NVARCHAR(128)     NOT NULL,
    SupersededAt     DATETIMEOFFSET(7) NULL,
    SupersededBy     NVARCHAR(128)     NULL,
    DbLogin          NVARCHAR(128)     NOT NULL CONSTRAINT [DF_$(Prefix)META_StructureTask_Login] DEFAULT ORIGINAL_LOGIN(),
    CONSTRAINT [UQ_$(Prefix)META_StructureTask_Version] UNIQUE (TaskId, Version),
    CONSTRAINT [CK_$(Prefix)META_StructureTask_Parent] CHECK ((ParentNodeId IS NULL AND ParentP1s IS NOT NULL) OR (ParentNodeId IS NOT NULL AND ParentP1s IS NULL)),
    CONSTRAINT [CK_$(Prefix)META_StructureTask_Weight] CHECK (Weight > 0),
    CONSTRAINT [CK_$(Prefix)META_StructureTask_Percent] CHECK (PercentComplete BETWEEN 0 AND 100)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_$(Prefix)META_StructureTask_Project' AND object_id = OBJECT_ID(N'[$(Schema)].[$(Prefix)META_StructureTask]'))
CREATE INDEX [IX_$(Prefix)META_StructureTask_Project] ON [$(Schema)].[$(Prefix)META_StructureTask] (Project, SupersededAt);
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 67)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (67, N'067_zadania_struktury.sql', '0.71.0');
GO
