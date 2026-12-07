/* PZL-EV – migracja 065: wydajność zestawienia ACTUALS przy imporcie (docs/model-danych.md, CAN_Row i CAN_ActualsBalance).
   - Zestawienie CAN_ActualsBalance liczy aplikacja w trakcie zapisu wierszy pliku (0.69.0) – import nie czyta już wierszy
     pliku z CAN_Row procedurą CAN_BuildActualsBalance (PZLTEST: ok. 4 s na 385 tys. wierszy – kolumna nazwy wyłączała
     szybki tryb wsadowy). Procedura zostaje bez zmian jako wzorzec do przeliczeń (np. migracja 037).
   - CAN_Row: statystyki bez automatycznego odświeżania (NORECOMPUTE). Każdy import ACTUALS przekraczał próg zmian, więc
     pierwsze zapytanie po imporcie czekało na przeliczenie kilkunastu statystyk na całej tabeli (PZLTEST: ok. 7 s przy
     29,7 mln wierszy). Zapytania do CAN_Row filtrują po jednym pliku (FileId), więc nieaktualne statystyki nie zmieniają
     im planów. Statystyki utworzone później automatycznie na innych kolumnach znów będą odświeżane – w razie potrzeby
     ponownie: EXEC sp_autostats N'<schemat>.<prefiks>CAN_Row', 'OFF'. Odświeżenie ręczne: UPDATE STATISTICS … WITH NORECOMPUTE.
   Skrypt jest idempotentny. Uruchomienie: aplikacja (Diagnostyka → Migracja albo pytanie przy starcie); ręcznie:
       sqlcmd -S pzltestdb.intl.lmco.com -d PZLTEST -E -f 65001 -v Schema=FINOP Prefix=PZLEV_ -i 065_statystyki_can_row.sql */

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'[$(Schema)].[$(Prefix)CAN_Row]') IS NOT NULL
    EXEC sp_autostats N'[$(Schema)].[$(Prefix)CAN_Row]', 'OFF';
GO

IF NOT EXISTS (SELECT 1 FROM [$(Schema)].[$(Prefix)META_SchemaVersion] WHERE Version = 65)
INSERT INTO [$(Schema)].[$(Prefix)META_SchemaVersion] (Version, Script, MinAppVersion)
VALUES (65, N'065_statystyki_can_row.sql', '0.69.0');
GO
