/* PZL-EV – migracja 066: wskaźniki programu zapisane po zakończeniu przebiegu (docs/funkcjonalnosc.md – ekran Program, zakładka Wskaźniki).
   - RUN_Indicators: stan zakładki Wskaźniki (kafelki wskaźników, struktura w liczbach, „Skąd są dane”) policzony przez aplikację,
     gdy uruchomienie przebiegu programu kończy się stanem zakończony / z ostrzeżeniami / z błędami (zaakceptowanymi); jeden wiersz
     na uruchomienie (ponowne zakończenie tego samego uruchomienia – nadpisanie). Payload – JSON (IndicatorsPayload w aplikacji).
     Ekran programu czyta ostatni wiersz programu zamiast budować strukturę (P1S, ACTUALS, PZLPROD) przy każdym otwarciu.
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 066_wskazniki_przebiegu.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'[$(Schema)].[$(Prefix)RUN_Indicators]') IS NULL
CREATE TABLE [$(Schema)].[$(Prefix)RUN_Indicators] (
    PinId    BIGINT             NOT NULL CONSTRAINT [PK_$(Prefix)RUN_Indicators] PRIMARY KEY,
    Project  VARCHAR(20)        NOT NULL,
    SavedAt  DATETIMEOFFSET(7)  NOT NULL,
    SavedBy  NVARCHAR(128)      NOT NULL,
    Payload  NVARCHAR(MAX)      NOT NULL,
    INDEX [IX_$(Prefix)RUN_Indicators_Project] (Project, SavedAt)
);
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 66)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (66, N'066_wskazniki_przebiegu.sql', '0.70.0');
GO
