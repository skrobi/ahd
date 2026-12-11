# PZL-EV – Performance Objectives

Zakres: nakładka **Performance Objectives** – nadrzędna struktura kontraktu po stronie CES, która wyznacza
zakres projektu PZL-EV i oś raportowania wykonania (nie tylko po elemencie kosztowym). Tworzona przy zakładaniu
projektu, edytowalna.

Powiązane: `docs/funkcjonalnosc.md` (F01 – kreator projektu), `docs/zrodla-danych.md` (struktura CES, drzewo P1S), `docs/slowniki.md`
(słownik „WP i CAM” – osobny), `docs/model-danych.md` (encja, przypięcie przez przebieg).

---

## 1. Czym jest Performance Objectives

- **Struktura kontraktu** – hierarchiczne drzewo elementów WBS CES (poziomy 1..n), po którym raportuje się
  wykonanie kontraktu.
- **Wyznacza zakres projektu PZL-EV** – elementy objęte nakładką to elementy projektu. Koszty (ACWP, Actual DLH)
  przypisuje do WP podglądowo zakładka Struktura (rozdz. 4.2); przypisanie kosztów i zaawansowania w przebiegu –
  na późniejszym etapie (rozdz. 6).
- **Edytowalna** – strukturę SAP można zmieniać i **grupować elementy PSP we własnych, wirtualnych węzłach**
  (węzły raportowe utworzone w aplikacji, bez odpowiednika w SAP).

---

## 2. Kotwica CES i strona P1S

- Kotwicą jest **CES**. Kluczem elementu jest kolumna **`WBS element`** (element PSP CES, np. `4D06WP`,
  `4D06WP.RA`, `4D06WP000001`); `Project definition` to projekt CES (np. `4D06WP`).
- Strona **P1S wchodzi do drzewa jako dodatkowe zadania / informacja**, nie jako osobny zakres
  (`ObjectivesMapping`):
  - kolumna `Legacy WBS` z Excela (np. `AC-CAB.6.38`) – kod P1S węzła,
  - poddrzewa `Legacy WBS` z `LOG.WBS` (PZLPROD, po `PARENT`, odczyt na żywo) – P1S bywa rozbudowane głębiej niż
    `Legacy WBS`; element należy do najbliższego kodu węzła nad nim.

---

## 3. Źródło i edycja

- **Utworzenie przy zakładaniu projektu** (krok „Performance Objectives” – `docs/funkcjonalnosc.md`, F01):
  wczytanie z **Excela** (układ w rozdz. 5) albo budowa ręczna.
- **Edycja w kreatorze:** dodawanie i przenoszenie elementów, tworzenie wirtualnych węzłów grupujących,
  zmiana nazw (rozdz. niżej – elementy w strukturze).
- **Po utworzeniu projektu** (ekran Projekt, zakładka Struktura):
  - „Dołóż z Excela” – kolejny eksport SAP dokłada elementy, których nakładka jeszcze nie ma (np. kolejne
    `Project definition` – projekt PZL-EV „kabina” obejmuje kilkanaście projektów CES, uruchamianych z czasem), pod
    ich rodzica z pliku (istniejący element albo nowy); istniejące węzły, węzły wirtualne i zmiany w aplikacji
    zostają bez zmian;
  - „Edytuj Performance Objectives” – ten sam edytor co w kreatorze (przeciąganie, przesuwanie, poziom wyżej,
    usuwanie, węzły wirtualne, elementy CES); „Wczytaj Excel” w edytorze **podmienia** strukturę strukturą z pliku
    (elementy o tym samym `WBS element` zachowują identyfikator i historię; węzły wirtualne i ręczne zmiany nie są
    przenoszone). Zapis „Zapisz Performance Objectives” tworzy nowe wersje zmienionych węzłów, „Anuluj” odrzuca zmiany.
    Tabela edytora na ekranie projektu sięga do dołu okna (jak tabela struktury); w kreatorze – stała wysokość;
  - w tabeli struktury zmienia się nazwę węzła i `Legacy WBS` – na ekranie
    webowym (rozdz. 4.2a) nazwa i P1S węzła są częścią zmian drzewa i zapisują się przyciskiem „Zapisz strukturę”.
- **Element CES należy do co najwyżej jednej nakładki** (jednego projektu) – element z nakładki innego projektu
  jest odrzucany przy wczytaniu i zapisie (ERROR z kodem projektu, który go ma).
- **Elementy w strukturze:** przenoszenie z poddrzewem (przeciągnięcie na inny węzeł albo na korzeń, zmiana kolejności:
  wyżej / niżej / na początek / na koniec rodzeństwa, poziom wyżej); usunięcie węzła przenosi jego elementy poziom
  wyżej. Level jest przeliczany z głębokości drzewa. W edytorze: wszystkie polecenia na jednym pasku nad tabelą
  (wczytaj Excel, wyczyść, + węzeł wirtualny, + element CES, grupuj, kolejność, usuń, zwiń / rozwiń); nazwa, Element CES
  (bez węzłów wirtualnych) i P1S zmienia się w komórkach tabeli (dwuklik, F2 albo pisanie; Enter zatwierdza, Esc
  anuluje; pusta nazwa – bez zmiany), nowy węzeł zaczyna od edycji nazwy; zwijanie węzłów (▸ / ▾, „Zwiń wszystko”, „Rozwiń
  wszystko”), zaznaczenie kilku wierszy (Ctrl / Shift) i menu prawego przycisku myszy – „Przenieś do” (najwyższy poziom
  albo węzeł wirtualny; zaznaczone trafiają na koniec jego elementów w kolejności drzewa), „Grupuj w nowy węzeł” (nowy
  węzeł wirtualny w miejscu pierwszego zaznaczonego z zaznaczonymi jako elementami), kolejność, zwijanie.
- Nakładka należy do projektu i ma historię zmian (`docs/model-danych.md`, rozdz. 3). Przebieg czyta ją
  w stanie na swój znacznik stanu (`docs/model-danych.md`, rozdz. 4.2).
- Nie jest to automatyczny import RABIT – to ręczny Excel eksportowany z SAP.

---

## 4. Relacja do innych pojęć

| Pojęcie | Relacja |
|---|---|
| Struktura P1S (`LOG.WBS`) | czytana na żywo z PZLPROD; poddrzewa pod `Legacy WBS` węzłów (rozdz. 2) |
| Słownik „WP i CAM” | **osobny** (`docs/slowniki.md`, rozdz. 3); powiązanie z węzłem nakładki przez `Legacy WBS` (rozdz. 4.1) |
| Zakres projektu | wyznaczany przez nakładkę |
| Koszty i zaawansowanie | podgląd: ACWP i Actual DLH przypisane do WP w zakładce Struktura (rozdz. 4.2); przypisanie w przebiegu (P3) i zaawansowanie – później (rozdz. 6) |

### 4.1 Powiązanie nakładki z WP

- Kod P1S węzła nakładki: `Legacy WBS` (rozdz. 2). Zakres projektu po stronie P1S to kody
  P1S elementów nakładki i elementy `LOG.WBS` pod nimi. Element P1S należy
  do projektu, gdy jest jednym z tych kodów, leży pod nim w `LOG.WBS` (należy do najbliższego kodu nad nim) albo
  jego kod zaczyna się od kodu z kropką (np. `AC-CAB.6.38.01` pod `AC-CAB.6.38`).
- WP ze słownika „WP i CAM” podpina się pod węzeł nakładki, którego kod P1S obejmuje element (najdłuższy pasujący
  kod; przy kilku węzłach z tym kodem – pod najgłębszy). Węzeł wirtualny ma WP swoich elementów; sumy węzła obejmują jego poddrzewo, każdy WP liczony raz.
- **WP na każdym poziomie, jeden na ścieżce drzewa:** WP (znacznik tak / nie) można zaznaczyć w elemencie P1S, w węźle
  nakładki z dziećmi i w węźle wirtualnym. WP węzła obejmuje cały węzeł z poddrzewem (budżet kontrolowany na tym poziomie:
  koszty i godziny węzła i dzieci sumują się do tego WP), więc pod nim nie zaznacza się WP, a nad WP – też nie (WP
  w poddrzewie). Kluczem WP w słowniku „WP i CAM” (kolumna „Element P1S”) jest kod P1S węzła, a węzeł bez kodu P1S (węzeł
  wirtualny, element CES bez `Legacy WBS`) ma **numer wirtualny `V-{NodeId}`** (`ObjectivesMapping.WpKeyOf`; NodeId
  z globalnej sekwencji – unikalny, bez zmiany schematu). **Kod P1S to jeden WP:** węzeł z tym samym kodem P1S co przodek
  (np. wiersz grupy i jego pierwsze dziecko z tym samym `Legacy WBS` w Excelu PO) nie ma własnego WP – WP z tym kodem
  pokazuje się tylko w najwyższym wierszu z kodem, niżej – jako WP nadrzędny (↑); zaznaczenie WP w takim wierszu jest
  zablokowane z podpowiedzią „Ten sam kod P1S … co węzeł nadrzędny …” (`StructureRow.SameCodeAs`). Węzeł jeszcze niezapisany nie ma numeru – WP po „Zapisz
  strukturę”. Numer wirtualny należy do zakresu projektu (`P1sScope`). Zagnieżdżone WP sprzed tej reguły – brak „WP pod
  WP … – usuń jeden z nich”.
- Element nakładki, pod którym i nad którym nie ma żadnego WP, jest brakiem w bazie analitycznej (kreator, krok 5).
- Element CES bez `Legacy WBS` nie ma kodu P1S (bez godzin z produkcji, WP tylko z numerem wirtualnym) – kolumna Braki w strukturze;
  brak PZLPROD – WARNING z powodem (zakres P1S bez poddrzew `LOG.WBS`).

### 4.2 Struktura projektu (ekran Projekt)

Zakładka **Struktura** ekranu Projekt to tabela-drzewo na wzór Deltek Cobra: nakładka połączona z harmonogramem
i budżetem (`StructureBuilder`).

- **Wiersze:** węzły nakładki, a pod każdym – elementy P1S rozwinięte z `LOG.WBS` spod jego kodu (rozdz. 4.1).
  Wiersz węzła pokazuje jego kod P1S (`Legacy WBS`). Rozwinięcie zatrzymuje się na kodzie innego
  węzła (ten element jest pod swoim węzłem), więc każdy element P1S występuje raz. Element ze słownika „WP i CAM”,
  którego nie ma w `LOG.WBS` (np. bez PZLPROD), jest pod wierszem o najdłuższym pasującym kodzie, a bez niego –
  w grupie „Elementy P1S spoza struktury”.
- **Kolumny w grupach** (`StructureColumns`) – jedna struktura WBS dla perspektywy operacyjnej (godziny) i finansowej
  (koszty); grupy zwijane jak grupowanie kolumn w Excelu („−” nad pierwszą kolumną grupy, zwinięta grupa – kolumna
  „+ Grupa”); Schedule, Operational EV, Materials i Financial EV domyślnie zwinięte. Nazewnictwo EVM: BCWS / BCWP / ACWP.
  Opis każdej kolumny – podpowiedź nagłówka i okno „Skróty i opis kolumn” (przycisk „?” nad tabelą). Kolumny z danych
  (PZLPROD, ACTUALS, wyliczone) – tylko do odczytu (nagłówek kursywą).

  | Grupa | Kolumny |
  |---|---|
  | WBS Attributes | WBS Name (drzewo, zamrożona; poziom – wcięcie i linie drzewa łączące węzeł z rodzicem; ikona: Σ – węzeł sumujący węzły podrzędne (wirtualny – w kolorze akcentu), paczka i znacznik „WP” z pogrubioną nazwą – WP, wyciszona ikona i nazwa – wiersz wchodzący do WP nadrzędnego, warstwy – element P1S, plik – liść, iskra – nowy element z ACTUALS), Braki, CES Element, Legacy Element (P1S) i Performance Obligation (domyślnie schowane – „+” w nagłówku WBS Name), WP (checkbox), CAM (CAM główny i CAM-owie rodzajów kosztu po przecinku; klik w trybie edycji – okno „CAM WP”: CAM główny, Godziny, Materiały, Narzut materiałowy, Inne koszty – CAM Hours, CAM Materials, CAM Materials Overhead, CAM Other z „WP i CAM”, lista osób, puste – CAM główny; bez osobnych kolumn w tabeli), Estymacja CAM (tylko odczyt – status estymacji WP w bieżącym cyklu modułu CAM; kolor wiersza WP: czerwony – niekompletna (któryś CAM WP nie wysłał swojej części: brak, szkic albo zwrócona), zielony – komplet (każda część wysłana albo zatwierdzona); bez koloru – cykl zamknięty (w przebiegu cyklu zatwierdzone „Zamknięcie okresu” albo przebieg zakończony) albo WP niewymagający estymacji (bez CAM, zakończony); opis – stan części każdego CAM-a; wymagany WP – z CAM-em, niezakończony; `IRunLauncher.CamCycleClosed`; ikona historii i licznik [wprowadzone/wszystkie] – ile części WP (CAM-ów) ma zapisaną estymację w cyklu, szkic też (`StructureRow.CamEntered`); dwuklik – okno „Estymacje CAM” (`Projects.CamEstimates`, tylko podgląd): każda część – CAM, status, wartości lat, prognozowany koniec, kto i kiedy wysłał i ocenił, historia: kiedy, kto, status, co się zmieniło, komentarz), Cost Category (lista kategorii projektu), MPK (lista MPK ze „Stawek wydziałów” – „WP i CAM”) |
  | Baseline (wpisywane) | Baseline Start, Baseline Finish, BAC Hours, BAC Material, BAC Cost (z wyceny) – „Harmonogram i budżet” |
  | Schedule | Actual Start, Actual Finish – data wpisana dla WP w „Harmonogram i budżet” (Actual Start / Actual Koniec), a bez niej z produkcji: start – najwcześniejszy `GSTRI` zleceń, koniec – najpóźniejszy `LTRMI`, gdy wszystkie zlecenia zamknięte (inaczej puste); element wirtualny – `DATA_REAL` operacji; Forecast Start, Forecast Finish (wpisywane); Status (zakończony / w toku / nie rozpoczęty – z dat rzeczywistych) |
  | Operational EV | TECH Hours (AHD: TECH ÷ produktywność IPT + DJK), BCWS Hours (TECH Hours WP rozłożone liniowo na dni robocze pn–pt baseline, stan na dziś), BCWP Hours (TECH_PON ÷ produktywność + DJK), % Complete (BCWP Hours ÷ TECH Hours × 100 – jak EV ÷ BAC raportu S70MR), ACWP Hours (CATS), ETC Hours (wpisane – „ETC HOURS”, a bez nich TECH_DO_PON ÷ produktywność + DJK), EAC Hours (ACWP Hours + ETC Hours), SPI (h), CPI (h) |
  | Materials (vAPD: USD → waluta projektu, kurs bieżący) | Material Value (wszystkie części, bez fee), Material Fee (narzut Z_CLO), Material Delivered (dostarczone / wydane), Material ETC (wpisane – „ETC MATERIAL”, a bez nich Value − Delivered), % Delivered, PN / Delivered (liczba numerów części), Next Delivery (najbliższy rok planowanej dostawy) |
  | Financial EV | BCWS (BAC Cost × udział dni roboczych baseline), BCWP (BAC Cost × BCWP Hours ÷ TECH Hours, najwyżej BAC Cost), ACWP Hours, ACWP Materials, ACWP Materials Overhead, ACWP Other (rodzaj kosztu Hours / Materials / Materials Overhead / Other cost elementu w Cost Category; suma = ACWP), ACWP, Actual DLH, Δ DLH vs CATS, SV, CV, SPI, CPI, Material Overhead ETC (wpisywane – „ETC MATERIAL OVERHEAD”: narzut materiałowy do poniesienia), Other ETC (wpisywane – „ETC OTHER”: inne koszty do poniesienia), ETC Cost, EAC (ACWP + ETC Cost), VAC (BAC Cost − EAC), % Spent (ACWP ÷ BAC Cost) |

  **ETC Cost** WP = ETC Hours × stawka MPK (Labor Rate × Overhead – brak Overhead: 1; słownik „Stawki wydziałów”, bieżący
  rok, PLN) × kurs + Material ETC + Material Overhead ETC + Other ETC – w walucie projektu: kod z kolumny waluty zestawu walutowego ACTUALS („Parametry
  projektu”) w danych projektu (nagłówek ekranu: „Waluta: …”), kursy do PLN ze słownika „Kursy walut” (najnowszy okres nie
  późniejszy niż bieżący). Brak MPK – ETC Cost pusty i brak „WP bez MPK”; brak stawki MPK na rok, kursu albo kilka walut
  w kolumnie waluty zestawu – powód w brakach.
  **Waluta w strukturze:** wszystkie kwoty w walucie projektu (zestaw walutowy ACTUALS – Object albo Report currency).
  Materiały z vAPD (USD) – kurs bieżący z „Kursy walut” (brak kursu USD – kolumny materiałów i ETC Cost puste); kwoty
  „Harmonogram i budżet” (BAC Material, BAC Cost, ETC MATERIAL) zapisują walutę, w której je wpisano (kolumna `Waluta`) –
  po zmianie zestawu przeliczone kursem bieżącym, brak kursu – puste i brak „budżet w … – brak kursu”. ETC
  Hours i Material ETC podaje docelowo CAM w osobnym formularzu (powiadomienie w przebiegu, uprawnienia); do tego czasu
  wpisywane w tabeli struktury (wartość z produkcji – wyszarzona, wyczyszczenie przywraca produkcję).

  **Wiersz z własnym WP** pokazuje ten WP: budżet i daty (edytowalne, także gdy pod nim są inne WP), godziny z PZLPROD
  przypisane do WP oraz PV / EV. Godziny i koszty elementu trafiają do WP w górę drzewa (własnego albo przodka – jeden
  WP na ścieżce, rozdz. 4.1). **Wiersz bez własnego WP** – sumy WP i elementów poddrzewa (każdy element raz; kilka węzłów z tym samym kodem –
  w najgłębszym).
  **Wydzielenia godzin** (np. malowanie, kontrola, obróbka z jednego elementu P1S): węzeł wirtualny nakładki (edycja
  Performance Objectives – „+ węzeł wirtualny”, albo kolumna Legacy Element w wierszu węzła) z kodem P1S
  `ELEMENT_P1S.NAZWA.CPLGR`, np. `AC-R39.1.18.03.25.PAINT.W20`, `AC-R39.1.18.03.25.QUALITY.DJ`,
  `ELEMENT.MACHINING.W30` (nazwa węzła np. „Produkcja CNC”). Element – najdłuższy prefiks kodu, który jest w `LOG.WBS`;
  za nim nazwa i CPLGR (grupa stanowisk, prefiks – `W5` obejmuje W51, W52…; kilka wydzieleń jednego elementu – najdłuższy
  pasujący CPLGR). Operacje `vAHDD` elementu z tą grupą stanowisk (z DJK stanowiska) należą do węzła i są odejmowane od
  elementu – reszta zostaje na elemencie. Węzeł ma WP, CAM, Cost Category, budżet i daty jak element P1S; materiały i ACWP
  zostają na elemencie. SWBS nie jest brany pod uwagę. Kod niezgodny z konwencją – brak „kod wydzielenia” w kolumnie Braki,
  powód w podpowiedzi nazwy i w statusie „Produkcja (PZLPROD)” (zakładka Wskaźniki). Godziny wydzielane są tylko z operacji samego elementu
  (PSPNR) – operacje elementów pod nim w `LOG.WBS` wydziela się kodem z ich elementem. Kod wydzielenia elementu `LOG.WBS`
  spod węzła należy do zakresu projektu także wtedy, gdy kod elementu nie zaczyna się od kodu węzła z kropką (np.
  `XYZ-1.PAINT.W20` pod `AC-CAB.6.38.07`). Węzeł wirtualny, którego `Legacy WBS` to zwykły element `LOG.WBS` (nie kod
  wydzielenia), pokazuje godziny samego elementu.
  Dane produkcyjne są czytane na żywo (`IPzlProdSource.Production`, filtr – zakres P1S projektu) przy
  otwarciu projektu, „Odśwież P1S i koszty” i po zmianie Legacy WBS; chwila odczytu – w statusie zakładki Wskaźniki
  („Produkcja (PZLPROD) …”). Kolumny mają stałą szerokość – przy kolejnych kolumnach tabela przewija się w poziomie. Tabela kończy się na dole okna (wysokość
  dopasowana do okna przy każdej zmianie jego rozmiaru, bez górnego limitu; strona bez przewijania – wiersze przewija
  tabela; przy zwiniętym menu – szersza); skróty klawiszowe i opis kolumn – okno „?”; daty danych RABIT i produkcji,
  źródło ACTUALS struktury i waluta – pierwszy wiersz zakładki Wskaźniki („Status”). Komunikaty (operacja w toku – „Trwa…”,
  wynik zapisu, wczytania, wklejenia) – jedna linia o stałej wysokości pod nagłówkiem projektu (pełna treść w podpowiedzi); pokazanie i ukrycie
  komunikatu nie przesuwa zakładek ani tabeli.
- **WP** to znacznik wiersza (element P1S, węzeł nakładki, węzeł wirtualny), który wskażą finansiści: zaznaczony wiersz
  jest pakietem pracy i ma mieć koszty i budżet – z całym poddrzewem (rozdz. 4.1). Kodem nowego WP jest kod P1S wiersza,
  a bez kodu – numer wirtualny `V-{NodeId}` (WP zapisany już w słowniku zachowuje swój kod). WP nie jest osobnym poziomem
  drzewa. Pod WP i nad WP znacznika nie można zaznaczyć, w wierszu z kodem P1S przodka – też nie (zaznacza się go w
  najwyższym wierszu z tym kodem); podpowiedź komórki podaje powód (`StructureEdits.WpBlocked`).
- **CAM** wybiera się z listy osób z wyszukiwaniem po fragmencie USRID albo imienia i nazwiska (słownik Osoby wczytywany
  z HR – `docs/slowniki.md`, rozdz. 2; ta sama lista co w tabeli słownika): zapisywany jest USRID, wyświetlane imię
  i nazwisko. CAM zapisany spoza słownika jest na liście pod swoją wartością.
- **Cost Category** – kategoria WP jako rodzaj kosztu (np. Production, Programs), żeby raportować nie tylko po elementach
  WBS, ale i po kategoriach (wiele WP w jednej kategorii). Wybiera się ją z listy słownika projektu „Kategorie WBS”
  (`docs/slowniki.md`, rozdz. 3 – edycja w zakładce Słowniki projektu); zapisywana w „WP i CAM” przy WP elementu (wybór
  kategorii w wierszu bez WP zaznacza WP, odznaczenie WP ją usuwa). To nie jest globalny słownik Cost Category (numer
  elementu kosztowego). Kategoria zapisana spoza słownika (np. Labor / Material / Subcontract) jest na liście
  pod swoją wartością; zapis takiej kategorii – WARNING.
- **Sumy:** budżet i daty wiersza obejmują poddrzewo, każdy WP liczony raz; braki – element nakładki bez WP,
  WP bez budżetu.
- **ACWP** (tylko do odczytu): koszt rzeczywisty narastająco z danych ACTUALS zatwierdzonego przebiegu – stan z przypięcia ostatniego
  uruchomienia z zakończonym etapem „Zatwierdzenie ACTUALS”, bez niego ostatni import (`docs/pipeline-fazy.md`, rozdz. 4.1; tag
  „ACTUALS struktury” w statusie zakładki Wskaźniki) (pole kwoty ze słownika
  „Parametry projektu”, domyślnie waluta obiektu – PLN; bez wykluczeń
  projektu i bez cost elementów oznaczonych „Rozliczeniowy” w słowniku Cost Category (słownik efektywny projektu,
  bez względu na klasę obiektu partnera); procedura `REP_ProjectCostsByElement`, `docs/model-danych.md`,
  migracje 016–017, 043). Projekt CAS – ACWP to koszt PLN z ACTUALS po narzutach CAS (TOTAL COST), w walucie projektu
  kursem CAS okresu kosztu; ACWP Hours / Materials / Materials Overhead / Other – według rodzaju kosztu cost elementu z jego narzutami;
  brak kursu CAS – ACWP pusty z błędem (`docs/slowniki.md`, rozdz. 6.1). Bez oznaczenia cost elementów rozliczeniowych element WBS rozliczany co miesiąc ma ACWP 0. Koszt elementu CES trafia
  do WP jego węzła (kod P1S albo numer wirtualny), a bez niego – do WP przodka, a bez niego – do jedynego WP pod węzłem. Brak WP („koszt bez WP”) albo kilka WP pod
  węzłem („koszt niejednoznaczny” – reguła rozdziału to O45) – koszt bez przypisania, w kolumnie Braki. Wiersz węzła
  pokazuje koszt elementów CES swojego poddrzewa, wiersz elementu P1S – koszt przypisany do WP poddrzewa. **Do programu
  należą tylko wiersze ACTUALS elementów CES struktury** (WBS element węzła; wiersz bez WBS elementu – jego Project
  definition; migracja 063) – Project definition zapisany w węźle nie wybiera danych, więc program może łączyć kilka
  projektów CES pod węzłami wirtualnymi. PSP spoza struktury nie liczy się do programu (ACWP, raporty, przebieg) – edycja
  struktury pokazuje go jako nowy element do decyzji. Kafelki ACWP i „Koszt bez WP” w zakładce
  Wskaźniki. Koszty są czytane przy pierwszym otwarciu projektu w sesji aplikacji, na „Odśwież” i po zakończonym przebiegu (nie po każdym zapisie wiersza ani przy przejściu między zakładkami – rozdz. 4.2a).
  **Z kiedy są dane** – w statusie zakładki Wskaźniki (pierwszy wiersz): „Dane RABIT z … · import … · sprawdzone …” – data raportu w RABIT
  (modyfikacja pliku ACTUALS), data importu i ostatniego pobrania z RABIT; podpowiedź – każdy plik osobno. Ponowne
  pobranie raportu z tą samą treścią (import „pominięty” / „duplikat”) nie zmienia danych, ale przesuwa datę „dane z” na
  nowszy raport – wiadomo, że dane są aktualne na tę datę (`CAN_LatestFiles` + `META_SourceFileSeen`).
  To podgląd – formalny koszt WP liczy przebieg (P3, `ev.KosztWP`).
- **Daty rzeczywiste WP** (Actual Start, Actual Finish): data z raportu produkcyjnego (vAHDD) może zostać nadpisana –
  WP bez danych produkcyjnych (daty podaje CAM) albo prace zakończone, choć jedna operacja nie jest zamknięta (wyrobu nie
  ma już w zakładzie). Nadpisanie zapisuje się dla WP w „Harmonogram i budżet” (Actual Start / Actual Koniec); pusta
  komórka – data z produkcji (wyczyszczenie komórki przywraca datę z produkcji). Data z produkcji jest w tabeli wyszarzona,
  wpisana – zwykłym kolorem. Wiersz z WP w poddrzewie pokazuje daty WP: start najwcześniejszy, koniec najpóźniejszy, gdy
  wszystkie WP zakończone (wpisany start bez końca i bez daty końca z produkcji – WP trwa); wiersz bez WP – daty
  z produkcji poddrzewa.
- **Actual DLH** (tylko do odczytu): godziny rzeczywiste narastająco z tych samych danych ACTUALS co ACWP – kolumna „Total
  Quantity” (pole parsera `TotalQuantity`), te same wiersze (bez wykluczeń i rozliczenia wychodzącego) i to samo
  przypisanie do WP co ACWP – to samo wywołanie procedury `REP_ProjectCostsByElement` (parametr `@Hours`, kolumna
  `Hours`; migracja 036), jeden odczyt zrzutu ACTUALS dla obu kolumn. Godziny elementu bez WP zostają
  na węźle nakładki (bez osobnego braku). Brak pola godzin w parserze – kolumna pusta, ACWP bez zmian.
- **Pasek nad tabelą** – ikony z opisem w podpowiedzi: edycja Performance Objectives, dołożenie z Excela (eksport SAP),
  pobranie struktury do Excela, wczytanie struktury z Excela, rozwiń / zwiń wszystko, odświeżenie P1S i kosztów, cofnięcie wklejenia, odrzucenie
  niezapisanych zmian.
- **Struktura do Excela** – arkusz „Struktura”: całe drzewo (także zwinięte wiersze) w kolejności tabeli, nazwa wcięta
  według poziomu, kolumny Poziom, Rodzaj, Element CES, P1S, WP, CAM (USRID oraz imię i nazwisko), Cost Category, WP
  w poddrzewie, BAC HOURS, BAC MATERIAL, BAC, Baseline Start, Baseline Koniec, ACWP, Actual DLH, Braki, Uwagi (wartości jak w tabeli –
  sumy poddrzewa). Eksportowany jest stan zapisany; przy niezapisanych zmianach – najpierw zapis albo „Odrzuć niezapisane”.
  Kolumny do uzupełnienia mają żółty nagłówek z opisem w komentarzu: WP, CAM (lista osób w arkuszu „Listy”), Cost
  Category, Baseline Start, Baseline Finish, Actual Start, Actual Finish, BAC Hours baseline, BAC Material, BAC Cost.
- **Struktura z Excela** – „Wczytaj strukturę z Excela”: arkusz „Struktura” pobrany z aplikacji i uzupełniony ręcznie.
  Wiersz pliku → wiersz struktury po `Legacy Element (P1S)`; czytane są tylko kolumny do uzupełnienia: WP (niepusta
  komórka – element jest WP, kod WP = kod elementu), CAM (USRID), Cost Category, a w wierszu z WP (własnym albo
  zaznaczonym w pliku) – budżet i daty WP (Actual Start / Finish równe dacie z produkcji – bez nadpisania; budżet równy wartości z eksportu – w walucie projektu,
  pusty budżet eksportowany jako 0 – bez zapisu). Pusta komórka – bez zmiany (czyszczenie – w tabeli); pozostałe kolumny (sumy
  poddrzewa, AHD, ACTUALS) są pomijane. Pomijane z ostrzeżeniem: element P1S spoza struktury, budżet w wierszu bez WP;
  z błędem: niepoprawna liczba lub data, ten sam WP z innym budżetem w dwóch wierszach. Przed zapisem – podsumowanie
  (nowe WP, CAM, Cost Category, budżet i daty WP, pominięte) do potwierdzenia; zapis jak edycja w komórkach (jeden zapis
  na słownik, wiersz z błędem nie blokuje pozostałych).
- **Edycja w komórkach** (zapis od razu po zatwierdzeniu wiersza – Enter albo przejście do innego wiersza, bez
  osobnego „Zapisz”; Esc cofa): nazwa i `Legacy WBS` węzła → nakładka; WP, CAM i Cost Category wiersza z kodem P1S → „WP i CAM”
  (klucz – kod P1S; zaznaczenie WP albo wybór CAM tworzy przypisanie, odznaczenie WP je usuwa razem z budżetem WP, jeśli
  WP nie jest przypisany do innego elementu; WP można zapisać bez CAM – brak „WP bez CAM”, CAM uzupełnia się później);
  BAC HOURS, BAC MATERIAL, BAC, Baseline Start, Baseline Koniec, Actual Start, Actual Koniec wiersza z jednym WP w poddrzewie – własnym albo jedynym
  pod nim (np. węzeł nakładki nad elementem P1S z WP) → „Harmonogram i budżet” tego WP (klucz – WP); wiersz z kilkoma WP
  w poddrzewie pokazuje sumę i nie jest edytowalny. Walidacja jak przy zapisie słownika: ERROR blokuje zapis (zmiany zostają w wierszu, komunikat
  w linii komunikatów), WARNING nie wstrzymuje. Błąd, który słownik ma już w innym wierszu (np. element poza zakresem
  po odświeżeniu P1S), nie blokuje zmiany – jest ostrzeżeniem. Zmiana `Legacy WBS` razem z WP / CAM w jednym
  wierszu przypisuje WP do nowego kodu P1S. Kolumny zablokowane do edycji – lista `StructureEdits.Locked` (do ustalenia).
- **Jak w Excelu:** zaznaczanie komórek, pisanie zastępuje zawartość komórki, Ctrl+C / Ctrl+V – kopiowanie i wklejanie
  bloku od bieżącej komórki (jedna komórka wypełnia zaznaczenie, wiersz nagłówków pomijany, komórki, których w danym
  wierszu nie można zmienić, pomijane – liczba pod tabelą), Delete – wyczyszczenie (bez WP), Ctrl+D – wypełnienie w dół,
  WP z CAM i budżetem można wkleić za jednym razem: w wierszu, w którym WP jest właśnie zaznaczany (bez innych WP
  w poddrzewie), budżet i daty są od razu edytowalne i zapisują się pod nowym WP. Ctrl+Z / „Cofnij wklejenie” –
  cofnięcie ostatniego wklejenia, wyczyszczenia albo wypełnienia (do 20 kroków; komórki
  dostają wartości sprzed operacji i wiersze są ponownie zapisywane), Alt+→ / Alt+← – rozwinięcie / zwinięcie wiersza. Komórka liczby / daty z błędem jest podświetlona od razu po wpisaniu. Wiersz bieżącej komórki jest podświetlony ciemniejszym szarym (także po odświeżeniu danych); wiersz z niezapisanymi zmianami – żółty.
  **Zapis wsadowy:** wiersze zatwierdzone w krótkim czasie (kilka kliknięć WP w ciągu 0,3 s, Enter w kolejnych wierszach,
  wklejenie bloku, Delete, Ctrl+D, Ctrl+Z) idą jednym zapisem na słownik – „WP i CAM” i „Harmonogram i budżet” wczytane
  raz, zmiany wszystkich wierszy nakładane po kolei, jedna transakcja i jeden wpis w dzienniku na słownik
  (`ProjectService.SaveStructureEdits`); nazwa i `Legacy WBS` – wiersz po wierszu. Paczka z błędem (ERROR) albo konfliktem
  jest zapisywana wiersz po wierszu – poprawne wiersze się zapisują, błędne zostają żółte z komunikatem. Po serii – jedno
  odświeżenie danych projektu (każdy słownik czytany raz; osoby, nakładki innych projektów, foldery i koszty – z pamięci
  ekranu, ponownie przy „Odśwież P1S i koszty”). Pomiar (SQL Server lokalnie, 4 wiersze): zapis – 11 zapytań,
  odświeżenie – 6 zapytań; liczba zapytań zapisu nie rośnie z liczbą wierszy. Edycja w toku jest zatwierdzana przy
  wyjściu z tabeli (przycisk, inna zakładka). Wiersz z niezapisanymi zmianami (zapis w toku albo nieudany) jest żółty
  i zachowuje zmiany po odświeżeniu; powrót do listy i edycja Performance Objectives czekają na zapis. Odznaczenie WP
  z budżetem lub datami wymaga potwierdzenia (usuwa harmonogram WP).

---

### 4.2a Struktura na ekranie webowym

Zakładka **Struktura** ekranu programu (ekran webowy, `docs/architektura.md`, rozdz. 5.4) to ta sama tabela-drzewo
(wiersze, kolumny w grupach, edycja komórek i reguły jak w rozdz. 4.2) z edycją drzewa nakładki w tej samej tabeli –
bez osobnego edytora Performance Objectives. Tabela: TanStack Table (drzewo, grupy kolumn, filtr) i TanStack Virtual
(tylko widoczne wiersze); `app/web/src/screens/projects/structure/`.

- **Dane** – `Projects.GetStructure {code, refresh}` (`StructureApi`, `StructureSession` – odczyt słowników, kosztów
  i P1S, pamiętany do zapisu albo „Odśwież P1S i koszty”): wiersze z listą kolumn edytowalnych w wierszu,
  kolumny i grupy, listy CAM / Cost Category / MPK, węzły nakładki.
- **Jedna sesja programu** – zakładki Wskaźniki (`Projects.GetOverview {code, refresh}`) i Struktura korzystają z tej samej
  sesji struktury (`StructureApi.Session`): koszty ACTUALS, produkcja PZLPROD i struktura są czytane raz przy pierwszym
  otwarciu programu; przejście między zakładkami i powrót z menu nie czytają ich ponownie („Stan z …” w zakładce Wskaźniki –
  chwila odczytu). Ponowny odczyt: „Odśwież” w nagłówku programu, „Odśwież P1S i koszty” w Strukturze, zakończony przebieg
  programu (sesja oznaczona jako nieaktualna), import źródeł z ekranu programu. Struktura P1S (`LOG.WBS`) – raz na sesję
  aplikacji, ponownie tylko na „Odśwież”. Koszty ACTUALS (baza PZL_EV) czytane równolegle z odczytami PZLPROD (P1S,
  produkcja); czasy kroków – log `Program <kod>: przegląd / struktura (ekran webowy) …`. Z tych samych sesji korzysta lista
  zadań CAM (`CamWorkPackagesSource` – WP CAM-a ze struktur jego programów): lista pokazuje się od razu – programy z kosztami
  i produkcją w pamięci pełne, pozostałe bez kosztów ACTUALS i produkcji PZLPROD (`Cam.Load` → `pending`); ekran doczytuje je po
  kolei w tle (`Cam.LoadProgram`, najpierw programy z otwartym cyklem), a otwarcie WP doczytuje najpierw jego program. Kolejny
  CAM i powrót na ekran – z pamięci; słowniki programu („WP i CAM”, „Harmonogram i budżet”) – zawsze bieżące; „Odśwież” na
  ekranie CAM doczytuje produkcję i koszty jego programów od nowa.
- **Komórki czekają lokalnie do „Zapisz strukturę”** – zmiana WP, CAM, budżetu, dat… nie wywołuje zapisu ani
  przeliczenia tabeli (wcześniej każdy klik zapisywał i budował strukturę od nowa). Zmieniona komórka – żółta z paskiem;
  jedna pozycja na komórkę (powrót do wartości z bazy ją usuwa); zmiany przeżywają przełączanie zakładek (jak wersja
  robocza drzewa). „Zapisz strukturę” wysyła wszystkie komórki jedną paczką (`Projects.SaveStructureCells` – reguły
  i zapis `ProjectService.SaveStructureEdits`, jedno przeliczenie tabeli), potem zmiany drzewa; komórki odrzucone przez
  serwer zostają w zmianach z powodem w podpowiedzi. Jeden WP na ścieżce także w zmianach niezapisanych: WP nie zaznaczy
  się pod / nad WP zaznaczonym przed zapisem (`model.ts`, `wpConflict`); WP pod odznaczonym, jeszcze niezapisanym WP –
  po zapisie. „Wczytaj strukturę z Excela” i „Importuj źródła” wymagają zapisania albo odrzucenia komórek. Edycja: dwuklik, F2, Enter albo pisanie;
  listy z wyszukiwaniem (CAM, kategoria, MPK); WP – spacja albo klik (odznaczenie WP z budżetem – potwierdzenie);
  zaznaczenie zakresu (Shift, mysz), Ctrl+C / Ctrl+V (TSV – z Excela), Ctrl+D (wypełnij w dół), Delete (wyczyść);
  stan komórki (niezapisana / zapisywanie / błąd z powodem w podpowiedzi).
- **Drzewo zapisuje się przyciskiem „Zapisz strukturę”** (`Projects.ValidateObjectives` w trakcie edycji,
  `Projects.SaveObjectives` – `ObjectivesApi`, zapis jak „Zapisz Performance Objectives”; konflikt wersji – komunikat
  z „Wczytaj aktualną”). Polecenia: przeciągnięcie wiersza za uchwyt ⋮⋮ (górna część wiersza – przed, dolna – za,
  środek – do węzła; linia / podświetlenie celu), węzeł wirtualny, element CES, grupuj (Ctrl+G), przenieś do… (Ctrl+M,
  okno z wyszukiwaniem węzła), wyżej / niżej (Alt+↑/↓), poziom wyżej (Alt+Shift+←), usuń węzeł (Ctrl+Delete – elementy
  poziom wyżej), cofnij / ponów (Ctrl+Z / Ctrl+Y – zmiany drzewa i komórek w wersji roboczej). Zmienione węzły – kropka przy nazwie;
  „Odrzuć” – powrót do zapisanej struktury i komórek z bazy.
- **Podgląd i tryb edycji.** Zakładka otwiera się w podglądzie: przeglądanie, wyszukiwanie, kopiowanie, rozwijanie,
  „Pobierz do Excela”, kolumny, „?” i „Zmiany ACWP” (dwuklik w kolumnie ACWP / PPM); komórki, wklejanie, przeciąganie
  i polecenia drzewa są wyłączone (komunikat „Podgląd – zmiany wprowadza się w trybie edycji”). „Edytuj strukturę” włącza
  tryb edycji (pamiętany per program przy przełączaniu zakładek; niezapisane zmiany drzewa – zawsze edycja): pasek
  „Zakończ edycję”, Cofnij / Ponów, „Dodaj” (węzeł wirtualny, element CES, wszystkie nowe z ACTUALS), „Excel”, „Importuj
  źródła”. „Zakończ edycję” przy niezapisanych zmianach (drzewa albo komórek) pyta: zapisz / odrzuć / zostań.
- **Menu prawego przycisku (PPM)** zastępuje przyciski poleceń drzewa (skróty zostają; także klawisz menu / Shift+F10):
  zaznacz / odznacz WP, zmień nazwę (F2), nowy węzeł wirtualny obok (Insert) / wewnątrz, nowy element CES, grupuj
  (Ctrl+G), przenieś do… (Ctrl+M), wyżej / niżej (Alt+↑/↓), na początek / na koniec (Alt+Home / Alt+End), poziom wyżej
  (Alt+Shift+←), usuń węzeł (Ctrl+Delete), kopiuj, „Zmiany ACWP” (kolumny ACWP), rozwiń / zwiń wszystko; polecenia
  działają na zaznaczonych wierszach. Upuszczenie pod ostatnim wierszem (strefa w trakcie przeciągania) – najwyższy
  poziom, na koniec. Esc – odznacz zakres. W trybie edycji element CES węzła niewirtualnego zmienia się w komórce (drzewo
  robocze; duplikat w nakładce – odrzucony). Nowy węzeł / grupa – od razu edycja nazwy.
- **Nowe elementy PSP z ACTUALS** (tryb edycji): elementy z ACTUALS spoza struktury każdego programu, z tym samym Project
  definition (z danych ACTUALS) co elementy struktury programu – np. `4D075E000002` obok `4D075E000001`
  (`IProjectStore.NewElements`, `StructureApi.Candidates`, `StructureView.Candidates`). Miejsce propozycji: pod najgłębszym
  węzłem niewirtualnym, od którego elementu z kropką zaczyna się kod; bez niego – węzeł z elementem = Project definition,
  a bez niego obok najpłytszego elementu z tym Project definition (pod jego rodzicem). Do czasu dodania nie liczą się do
  kosztów programu – wiersze „nowy” (kreskowane tło, ACWP i godziny) pod węzłem. Propozycją jest każdy taki element
  z wierszem ACTUALS – także tylko z kontem rozliczeniowym albo wykluczonym (np. `4D075D.01` z samym 41011001 Sales Billed);
  ACWP i godziny propozycji – jak koszty programu, bez kont rozliczeniowych i wykluczeń (wtedy 0).
  PPM „Dodaj do struktury” / „Dodaj wszystkie nowe pod …” / „Dodaj wszystkie nowe z ACTUALS” albo „Dodaj” → „Wszystkie
  nowe z ACTUALS” dodaje je do drzewa roboczego jako elementy CES (nazwa – „CO object name” wierszy ACTUALS elementu: najczęstsza, remis – późniejszy wiersz pliku; bez niej – kod elementu; do zmiany) – bez ponownego wczytania
  Excela; zapis – „Zapisz strukturę”.
- **Excel, import źródeł, „Zmiany ACWP”** – metody mostka; okna plików, logowania i „Zmiany ACWP” otwiera C# (frontend nie
  dotyka plików): `Projects.ExportStructure` (pobierz – też w podglądzie), `Projects.ReadStructureFile` → podsumowanie
  (nowe WP, CAM, kategorie, budżet, uwagi) z tokenem → `Projects.ApplyStructureFile` (zapis jak komórki),
  `Projects.ReadObjectivesFile` (`add` – „Dołóż elementy z Excela”, `replace` – „Wczytaj Excel – podmiana” z potwierdzeniem:
  zwraca drzewo do wersji roboczej, zapis – „Zapisz strukturę”), „Wyczyść nakładkę” (wersja robocza, potwierdzenie),
  `Projects.ImportSources`, `Projects.AcwpScope` (dwuklik w ACWP / ACWP Hours / Materials / Materials Overhead / Other – ekran „Zmiany ACWP”, `/projects/<kod>/acwp`).
- **Ustawienia użytkownika – per program:** zwinięte grupy kolumn, szerokości i ukryte kolumny zapamiętywane dla użytkownika
  i programu (`structure.layout.<program>` – `{ hidden, collapsedGroups, widths }`; plik ustawień w profilu Windows), wczytywane
  przy każdym otwarciu struktury programu. Program bez własnego układu – ostatnio wybrany w dowolnym programie
  (`structure.hiddenColumns`, `structure.collapsedGroups`, `structure.widths`), potem domyślny (ukryta Performance Obligation).
  Limit ustawień ekranu – 200 (`CommonBridgeMethods.MaxSettings`).

### 4.2b Zadania (Tasks)

Zadanie (Task) to dziecko **dowolnego** wiersza WBS zakładki Struktura – węzła nakładki (element CES, węzeł wirtualny) albo
wiersza P1S; nie na najwyższym poziomie i nie pod innym zadaniem. Wzór: Deltek Cobra **Steps / Milestones**, Open Plan
**Steps**. Ukończenie zadań pokazuje zaawansowanie wiersza nadrzędnego (ważona suma) – **tylko do wyświetlania**: bez wpływu
na BCWP, EV, silnik EVM (`docs/ev-obliczenia.md`) i przebieg (P5–P8).

- **Atrybuty:** nazwa (wymagana), waga (Weight > 0), % Complete (0–100, domyślnie 0), Baseline Start / Finish, Actual
  Start / Finish (opcjonalne), status wyliczany z % Complete: 0% – Planned, powyżej 0 i poniżej 100% – InProgress,
  100% – Completed. Zadanie **nie jest WP**: bez budżetu, CAM, Cost Category, MPK; nie wchodzi do słownika „WP i CAM”
  i nie generuje estymacji CAM. Należy do programu przez rodzica.
- **Wagi:** suma wag wszystkich zadań pod jednym rodzicem = 100 (pierwsze zadanie dostaje 100, kolejne – resztę do 100,
  a przy pełnej sumie 0 – użytkownik rozdziela wagi).
- **% Complete (Tasks)** wiersza rodzica = Σ (Weight × % Complete) / 100 – kolumna „% Complete (Tasks)” (grupa WBS
  Attributes), liczona na bieżąco po każdej zmianie wagi albo % Complete zadania (także niezapisanej), tylko do odczytu.
  W wierszu zadania ta sama kolumna to % Complete zadania (edytowalny), obok „Task Weight”.
- **Daty** zadania (jeśli podane) mieszczą się w zakresie dat rodzica: Baseline Start / Finish wiersza rodzica, a gdy
  wiersz ich nie ma i leży w WP – zakres tego WP; brak dat rodzica – bez ograniczenia. Start nie później niż koniec.
- **Edycja (tryb edycji):** „+ Zadanie” – menu PPM wiersza węzła lub P1S albo „Dodaj” → „Zadanie pod …” (zaznaczony węzeł);
  nowe zadanie zaczyna od edycji nazwy. W wierszu zadania zmienia się w komórkach nazwę, Task Weight, % Complete (Tasks),
  Baseline Start / Finish i Actual Start / Finish (także wklejanie, Ctrl+D, Delete); PPM – „Usuń zadanie”. Wiersz zadania:
  ikona listy kontrolnej, nazwa kursywą, wcięcie jak dziecko (zadania przed węzłami podrzędnymi i rozwinięciem P1S); bez
  znacznika WP, CAM, budżetu. Zmiany zadań należą do wersji roboczej drzewa (cofnij / ponów, „Odrzuć”, licznik zmian
  struktury).
- **Zapis – „Zapisz strukturę”** razem ze zmianami drzewa (`Projects.SaveObjectives` z listą zadań, jedna transakcja):
  ERROR – suma wag pod rodzicem ≠ 100, Weight ≤ 0, % Complete poza 0–100, data poza zakresem rodzica (komunikat z zakresem),
  start po końcu, zadanie bez nazwy albo bez rodzica; brak wiersza P1S rodzica w tabeli (np. bez PZLPROD) – WARNING. Ekran
  sprawdza to samo przed wysłaniem (`structure/tasks.ts`), C# ponownie (`StructureTasks.Validate`, daty – z wierszy
  wczytanej tabeli struktury). Zapis tworzy nowe wersje zmienionych zadań (historia jak węzły nakładki,
  `docs/model-danych.md`, migracja 067).
- **Usunięcie / przeniesienie rodzica:** zadania węzła idą z nim przy przenoszeniu (rodzic – identyfikator węzła); usunięcie
  węzła usuwa jego zadania (także „Wczytaj Excel – podmiana”, która nie przenosi węzła). Zadania wiersza P1S są przypięte do
  kodu P1S – gdy wiersza nie ma w tabeli (zmiana `LOG.WBS`), nie są widoczne i zostają w bazie.
- **Postęp od CAM-a (ekran CAM, formularz estymacji WP – sekcja „Zadania WP – postęp”):** zadania pod wierszem WP i wierszami
  w jego wnętrzu (`StructureTasks.ForWp` – wiersz rodzica z tym WP albo z WP odziedziczonym; zadanie bez wiersza rodzica w tabeli
  nie jest pokazywane), w grupach po wierszu rodzica z jego „% Complete (Tasks)”. CAM odhacza zadanie jako zrealizowane (100%,
  Actual Finish – dziś, gdy pusty; odznaczenie – % sprzed odhaczenia, a z zapisanego 100% – 0%) albo wpisuje % częściowy (poniżej
  100% – bez Actual Finish) i daty rzeczywiste. Zaawansowanie WP z zadań – zadania wiersza WP, a bez nich zadania jedynego wiersza
  w WP; w sekcji godzin podpowiedź „BAC godzin × (100% − zaawansowanie)” (bez zmiany propozycji). „Zapisz postęp zadań” – tylko
  zmienione zadania (`Cam.SaveTasks` → `ICamWorkPackages.SaveTaskProgress` → `ProjectService.SaveCamTaskProgress`), niezależnie
  od statusu estymacji: wyłącznie zadania tego WP, wyłącznie % Complete i daty rzeczywiste (nazwy, wagi, rodzic i nowe zadania –
  Struktura), kontrola `StructureTasks.ValidateProgress` (% 0–100, start nie później niż koniec, daty w zakresie rodzica), nowe
  wersje zadań z kontrolą równoczesnej zmiany (wersja, z której CAM zaczynał – `IProjectStore.SaveTaskProgress`), wpis w dzienniku
  programu. Niezapisany postęp – pytanie przy zamknięciu formularza. Bez wpływu na estymację, EVM i przebieg.
- **Poza zakresem v1:** wpływ na EVM / BCWP / przebieg, import i eksport zadań w Excelu struktury (kolumny zadań nie
  trafiają do arkusza „Struktura”), zadania wielopoziomowe, zatwierdzanie ukończenia, eksport do Cobra (Steps).

## 5. Układ Excela

Eksport struktury WBS z SAP (format `.xlsx`), kolumny:

`Project definition | Level | WBS element | Name | Person responsible | Applicant | Profit center |
Costing Sheet | Results Analysis Key | Statistical | Open Date | Legacy # | Cross reference | Status |
Acct asst elem.ind. | Created by | Company code | SAC Obj Number | Legacy WBS | Performance Obligation`

Kolumny istotne dla nakładki:

| Kolumna | Znaczenie |
|---|---|
| `Project definition` | projekt CES – kotwica (np. `4D06WP`) |
| `Level` | poziom w hierarchii (1 = korzeń); buduje drzewo |
| `WBS element` | element PSP CES – **klucz** (np. `4D06WP.RA`, `4D06WP000001`) |
| `Name` | nazwa elementu / zadania |
| `Person responsible` | osoba odpowiedzialna |
| `Profit center` | centrum zysku (np. `PIDCABIN`) |
| `Legacy WBS` | odpowiednik P1S – dodatkowe zadanie / informacja w drzewie (np. `AC-CAB.6.38`) |
| `Performance Obligation` | identyfikator zobowiązania wykonania (np. `SAC-PZLCABMY10-00001`) |
| `SAC Obj Number` | numer obiektu SAC (np. `6156`) |
| `Statistical`, `Acct asst elem.ind.` | znaczniki elementu: statystyczny / rozliczeniowy (`X`) |

Aplikacja (`PerformanceObjectivesReader`) czyta tylko kolumny z tabeli wyżej; pozostałe kolumny (`Applicant`,
`Costing Sheet`, `Results Analysis Key`, `Open Date`, `Legacy #`, `Cross reference`, `Status`, `Created by`,
`Company code`) są pomijane.

---

## 6. Poza bieżącym zakresem

Zakładka Struktura przypisuje już ACWP i Actual DLH do WP jako podgląd (rozdz. 4.2). Przypisywanie kosztów
rzeczywistych i zaawansowania do węzłów nakładki w przebiegu (P3, budowa gotowego raportu wykonania) to **późniejszy
etap** – dane będą przypisywane z plików (O45). Ten dokument opisuje nakładkę na etapie
tworzenia i utrzymania projektu.

---

## 7. Otwarte kwestie

| # | Kwestia |
|---|---|
| O45 | Przypisywanie kosztów i zaawansowania do węzłów nakładki (z plików) – późniejszy etap |
| O56 | Kiedy „% Complete (Tasks)” (rozdz. 4.2b) ma stać się źródłem EV dla WP – np. jako trzecie pochodzenie zaawansowania obok `PRODUKCJA` / `CAM`, i czy wtedy wymaga zatwierdzania ukończenia zadań |
