/* PZL-EV – odczyt danych produkcyjnych projektu z PZLPROD (tylko odczyt; docs/zrodla-danych.md, rozdz. 6).
   Wzorowane na raporcie produkcyjnym S70MR: filtr programu (Z_OPIS, SERNR_LO) zastąpiony zakresem P1S projektu.
   Wbudowane w aplikację (PzlEv.PzlProd.produkcja.sql) – wykonuje SqlPzlProdSource.Production.

   Wejście (aplikacja zakłada i wypełnia w tej samej sesji połączenia, bez praw zapisu w PZLPROD):
     #pspnr     (PSPNR BIGINT)                                   – elementy P1S zakresu projektu (LOG.WBS)
     #rule      (Code, PSPNR, SWBS, CPLGR, ARBPL)                – wydzielenia: węzły wirtualne nakładki z kodem ELEMENT_P1S.NAZWA.CPLGR
                                                                   (np. AC-R39.1.18.03.25.PAINT.W20); operacja elementu PSPNR, której
                                                                   CPLGR zaczyna się od CPLGR reguły (SWBS, ARBPL – NULL = dowolne),
                                                                   należy do wydzielenia Code (kilka – najdłuższy CPLGR, potem Code)
     #djk       (Prefix, Share)                                  – udział godzin jakości DJK wg prefiksu grupy stanowisk (IPT)
                                                                   (słownik „Wskaźniki DJK”; najdłuższy pasujący prefiks)
     #delivered (Status)                                         – statusy vAPD liczone jako dostarczone („Parametry produkcji”)
     @months    INT                                              – okno produktywności IPT w miesiącach („Parametry produkcji”)
     @divideZClo BIT                                             – wartość materiałów ÷ (1 + Z_CLO) („Parametry produkcji”)
   Nazwy widoków: $(vAHDD), $(vAHDD_PL_CPI), $(vAPD) – nazwy stałe w kodzie (SqlPzlProdSource); z konfiguracji (pzl-ev.json,
   PzlProd) pochodzi tylko schemat (LOG).

   Wynik 1 – godziny i daty po elemencie (PSPNR; VirtualCode – wydzielenie, inaczej NULL):
     AC = CATS; BAC = TECH ÷ produktywność IPT + DJK × TECH; EV = TECH_PON ÷ produktywność IPT + DJK × TECH_PON;
     ETC = TECH_DO_PON ÷ produktywność IPT + DJK × TECH_DO_PON (godziny do wykonania);
     produktywność IPT = Σ CzTechPon ÷ Σ CzRzecz z vAHDD_PL_CPI w oknie @months (brak – 1);
     Actual Start = MIN(GSTRI) (wydzielenie – MIN(DATA_REAL) jego operacji);
     Actual Finish = MAX(LTRMI) (wydzielenie – MAX(DATA_REAL)), gdy wszystkie operacje mają STAT = 'DONE', inaczej NULL;
     Plan Start / Plan Finish = MIN / MAX(DATA_PLAN) operacji – prognoza terminów WP, gdy nie jest wpisana (moduł CAM).
   Wynik 2 – materiały po PSPNR (vAPD, USD): wartość wszystkich części Σ NETWR_USD [÷ (1 + Z_CLO)] (Value), fee Σ NETWR_USD −
     Σ NETWR_USD ÷ (1 + Z_CLO) (Fee), wartość dostarczona – statusy #delivered (Delivered), liczba numerów części (MATNR):
     wszystkich i dostarczonych, najbliższy rok planowanej dostawy części niedostarczonych (YEAR(EINDT_MAX)).
   Wynik 3 – materiały niedostarczone po PSPNR i roku planowanej dostawy (YEAR(EINDT_MAX); brak daty – NULL), USD jak Value –
     propozycja materiałów w latach w estymacji CAM (docs/funkcjonalnosc.md, moduł CAM).
   Wynik 4 – ETC godzin po elemencie (PSPNR, VirtualCode) i planowanym roku poniesienia (R; brak – NULL), liczone jak ETC wyniku 1 –
     propozycja godzin w latach w estymacji CAM.
   Godziny operacji (produktywność IPT, DJK, wydzielenie) liczone raz – tabela #ops, z niej wyniki 1 i 4; wiersze vAPD zakresu –
   raz do #apd, z niej wyniki 2 i 3.

   Kroki (znacznik „-- @krok <nazwa>”) aplikacja wykonuje osobno w tej samej sesji połączenia – czas każdego w logu
   („PZLPROD produkcja …”):
     produktywnosc – produktywność IPT (niezależna od programu: aplikacja czyta ją raz na dzień i okno, potem wstawia
                     zapamiętane wiersze do #productivity – tabela o typach z $(vAHDD_PL_CPI), krok produktywnosc_tabela);
     operacje      – #ops z $(vAHDD); materialy – #apd z $(vAPD); wyniki – cztery wyniki.
   $(ahddFilter) / $(apdFilter) – filtr PSPNR w typie kolumny widoku (#ahddKey / #apdKey: liczba albo tekst – z zerami
   wiodącymi do długości kolumny i bez nich), żeby serwer mógł szukać po PSPNR zamiast czytać cały widok; nieznany typ – 1 = 1.
   Dopasowanie elementu – jak dotąd: TRY_CONVERT(BIGINT, PSPNR) = #pspnr.PSPNR. */

-- @krok produktywnosc
SELECT IPT, SUM(CzTechPon) / SUM(CzRzecz) AS Factor
FROM $(vAHDD_PL_CPI)
WHERE DataZakonczeniaOperacji >= DATEADD(MONTH, -@months, GETDATE())
GROUP BY IPT
HAVING SUM(CzRzecz) > 0 AND SUM(CzTechPon) > 0;

-- @krok produktywnosc_tabela
SELECT IPT, SUM(CzTechPon) / SUM(CzRzecz) AS Factor
INTO #productivity
FROM $(vAHDD_PL_CPI)
WHERE 1 = 0
GROUP BY IPT;

-- @krok operacje
WITH A AS (
    SELECT p.PSPNR, a.IPT, a.CATS, a.TECH, a.TECH_PON, a.TECH_DO_PON, a.STAT,
           TRY_CONVERT(DATE, a.GSTRI) AS GSTRI, TRY_CONVERT(DATE, a.LTRMI) AS LTRMI, TRY_CONVERT(DATE, a.DATA_REAL) AS DATA_REAL,
           TRY_CONVERT(DATE, a.DATA_PLAN) AS DATA_PLAN, TRY_CONVERT(INT, a.[R]) AS PlanYear,
           r.Code AS VirtualCode
    FROM $(vAHDD) a
    JOIN #pspnr p ON p.PSPNR = TRY_CONVERT(BIGINT, a.PSPNR)
    OUTER APPLY (
        SELECT TOP (1) x.Code
        FROM #rule x
        WHERE x.PSPNR = p.PSPNR
          AND (x.SWBS IS NULL OR x.SWBS = a.SWBS)
          AND (x.CPLGR IS NULL OR a.CPLGR LIKE x.CPLGR + '%')
          AND (x.ARBPL IS NULL OR x.ARBPL = a.ARBPL)
        ORDER BY LEN(x.CPLGR) DESC, x.Code) r
    WHERE $(ahddFilter))
SELECT A.PSPNR, A.VirtualCode, A.STAT, A.GSTRI, A.LTRMI, A.DATA_REAL, A.DATA_PLAN, A.PlanYear, A.CATS,
       A.TECH / ISNULL(P.Factor, 1) + ISNULL(K.Share, 0) * A.TECH AS Bac,
       A.TECH_PON / ISNULL(P.Factor, 1) + ISNULL(K.Share, 0) * A.TECH_PON AS Ev,
       A.TECH_DO_PON / ISNULL(P.Factor, 1) + ISNULL(K.Share, 0) * A.TECH_DO_PON AS Etc
INTO #ops
FROM A
LEFT JOIN #productivity P ON P.IPT = A.IPT
OUTER APPLY (
    SELECT TOP (1) d.Share
    FROM #djk d
    WHERE LEFT(A.IPT, LEN(d.Prefix)) = d.Prefix
    ORDER BY LEN(d.Prefix) DESC) K;

-- @krok materialy
SELECT p.PSPNR, v.STATUS, v.NETWR_USD, v.Z_CLO, v.MATNR, v.EINDT_MAX
INTO #apd
FROM $(vAPD) v
JOIN #pspnr p ON p.PSPNR = TRY_CONVERT(BIGINT, v.PSPNR)
WHERE $(apdFilter);

-- @krok wyniki
SELECT CAST(o.PSPNR AS NVARCHAR(50)) AS Pspnr, o.VirtualCode,
       CAST(SUM(o.CATS) AS DECIMAL(28,8)) AS AcHours,
       CAST(SUM(o.Bac) AS DECIMAL(28,8)) AS BacHours,
       CAST(SUM(o.Ev) AS DECIMAL(28,8)) AS EvHours,
       CAST(SUM(o.Etc) AS DECIMAL(28,8)) AS EtcHours,
       MIN(CASE WHEN o.VirtualCode IS NULL THEN o.GSTRI ELSE o.DATA_REAL END) AS ActualStart,
       CASE WHEN SUM(CASE WHEN o.STAT = 'DONE' THEN 0 ELSE 1 END) = 0
            THEN MAX(CASE WHEN o.VirtualCode IS NULL THEN o.LTRMI ELSE o.DATA_REAL END) END AS ActualFinish,
       MIN(o.DATA_PLAN) AS PlanStart, MAX(o.DATA_PLAN) AS PlanFinish
FROM #ops o
GROUP BY o.PSPNR, o.VirtualCode;

SELECT CAST(v.PSPNR AS NVARCHAR(50)) AS Pspnr,
       CAST(SUM(CASE WHEN s.Status IS NOT NULL
                     THEN v.NETWR_USD / IIF(@divideZClo = 1, 1 + ISNULL(v.Z_CLO, 0), 1) ELSE 0 END) AS DECIMAL(28,8)) AS Delivered,
       CAST(SUM(v.NETWR_USD / IIF(@divideZClo = 1, 1 + ISNULL(v.Z_CLO, 0), 1)) AS DECIMAL(28,8)) AS Value,
       CAST(SUM(v.NETWR_USD - v.NETWR_USD / (1 + ISNULL(v.Z_CLO, 0))) AS DECIMAL(28,8)) AS Fee,
       COUNT(DISTINCT v.MATNR) AS Parts,
       COUNT(DISTINCT CASE WHEN s.Status IS NOT NULL THEN v.MATNR END) AS PartsDelivered,
       MIN(CASE WHEN s.Status IS NULL THEN YEAR(v.EINDT_MAX) END) AS NextDeliveryYear
FROM #apd v
LEFT JOIN #delivered s ON s.Status = v.STATUS
GROUP BY v.PSPNR;

SELECT CAST(v.PSPNR AS NVARCHAR(50)) AS Pspnr, YEAR(v.EINDT_MAX) AS DeliveryYear,
       CAST(SUM(v.NETWR_USD / IIF(@divideZClo = 1, 1 + ISNULL(v.Z_CLO, 0), 1)) AS DECIMAL(28,8)) AS Value
FROM #apd v
LEFT JOIN #delivered s ON s.Status = v.STATUS
WHERE s.Status IS NULL
GROUP BY v.PSPNR, YEAR(v.EINDT_MAX);

SELECT CAST(o.PSPNR AS NVARCHAR(50)) AS Pspnr, o.VirtualCode, o.PlanYear,
       CAST(SUM(o.Etc) AS DECIMAL(28,8)) AS EtcHours
FROM #ops o
GROUP BY o.PSPNR, o.VirtualCode, o.PlanYear
HAVING SUM(o.Etc) <> 0;
