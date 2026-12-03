/* PZL-EV – migracja 061: program wskazuje szablon przebiegu identyfikatorem (docs/pipeline-fazy.md, rozdz. 4.1).
   „Parametry programu” → „Przebieg” zapisywał nazwę szablonu (DICT_RunDefinition.Code), więc nazwy szablonu nie można było zmienić.
   Teraz wartość to identyfikator szablonu – RowId bieżącego wiersza DICT_RunDefinition (stały przy zmianie nazwy). Skrypt zamienia
   zapisane nazwy na identyfikatory nową wersją wiersza (historia zostaje: stara wersja zamknięta SupersededAt, kto – „migracja 061”).
   Nazwa bez szablonu w bazie zostaje bez zmian (aplikacja potraktuje ją jak dotąd – szablon domyślny dla typu programu).
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 061_przebieg_programu_id.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

DECLARE @now DATETIMEOFFSET(7) = SYSDATETIMEOFFSET();
DECLARE @by NVARCHAR(128) = N'migracja 061 – przebieg programu identyfikatorem';
DECLARE @changes TABLE (Id BIGINT NOT NULL, NewValue NVARCHAR(400) NOT NULL);

INSERT INTO @changes (Id, NewValue)
SELECT s.Id, CONVERT(NVARCHAR(400), d.RowId)
FROM [$(Schema)].[$(Prefix)DICT_ProjectSetting] s
JOIN [$(Schema)].[$(Prefix)DICT_RunDefinition] d
  ON d.Project IS NULL AND d.SupersededAt IS NULL AND LTRIM(RTRIM(d.Code)) = LTRIM(RTRIM(s.Value))
WHERE s.Name = N'Przebieg' AND s.SupersededAt IS NULL;

UPDATE s SET SupersededAt = @now, SupersededBy = @by
FROM [$(Schema)].[$(Prefix)DICT_ProjectSetting] s JOIN @changes c ON c.Id = s.Id;

INSERT INTO [$(Schema)].[$(Prefix)DICT_ProjectSetting] (RowId, Version, Project, Name, Value, Description, RecordedAt, RecordedBy)
SELECT s.RowId, s.Version + 1, s.Project, s.Name, c.NewValue, s.Description, @now, @by
FROM [$(Schema)].[$(Prefix)DICT_ProjectSetting] s JOIN @changes c ON c.Id = s.Id;
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 61)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (61, N'061_przebieg_programu_id.sql', '0.66.0');
GO
