# Prosument Enea Itm Tool

Aplikacja dla prosumentów Enea do analizy energii wysłanej do sieci i pobranej z sieci. Importuje pliki CSV z godzinowymi danymi pomiarowymi pobrane z eBOK Enea i pokazuje sumy oraz wykres narastający, także po uwzględnieniu opustu (współczynnik 0,8 lub 0,7).

*Application for Enea (Poland) prosumers: imports hourly metering CSV files from the Enea customer panel and analyses the energy fed into and taken from the grid.*

![Okno aplikacji: panel sterowania, sumy energii i wykres narastający](docs/screenshot.png)

## Jak pobrać dane z Enea

1. W panelu klienta Enea otwórz dane godzinowe i wybierz zakres (np. rok).
2. Kliknij przycisk pobrania danych w formacie CSV.
3. W aplikacji kliknij **Importuj pliki CSV** i wskaż pobrany plik (albo przeciągnij go na okno).

Importowane dane są dopisywane do już zapisanych. Godziny, które już są w bazie, zostają zastąpione danymi z nowego pliku, więc ten sam plik można wczytać ponownie bez dublowania danych.

## Net-billing

Zakładka **Net-billing (RCE / RCEm)** szacuje wartość energii oddanej do sieci (po bilansowaniu godzinowym), która trafia do depozytu prosumenckiego: energia × cena × współczynnik depozytu (1,23 dla energii oddanej od 1.02.2025, wcześniej bez współczynnika), ceny ujemne liczone jako zero.

- **RCE (godzinowa)** – przycisk *Pobierz ceny RCE z PSE* pobiera ceny z publicznego API PSE (`api.raporty.pse.pl`, raport `rce-pln`) dla wybranego zakresu dat. Pobierane są tylko brakujące dni; ceny zostają w bazie. PSE publikuje je od 14.06.2024, więc wcześniejsza energia nie jest wyceniana. Ceny 15-minutowe są uśredniane do pełnych godzin, bo dane Enea są godzinowe.
- **RCEm (miesięczna)** – PSE nie udostępnia jej w API; wpisz ją w tabeli miesięcy (kolumna ✎, zł/MWh) z publikacji PSE.
- Kolumna **RCE − RCEm** porównuje obie metody tylko tam, gdzie są obie ceny – przydatne przy decyzji o (nieodwracalnym) przejściu na rozliczenie godzinowe.

To szacunek: depozyt pokrywa tylko opłaty za energię, jest ważny 12 miesięcy, a szczegóły rozliczenia zależą od umowy ze sprzedawcą.

## Rachunek

Zakładka **Rachunek** liczy kwotę do zapłaty w każdym okresie rozliczeniowym, na podstawie wszystkich zaimportowanych danych i cennika z faktury.

- **Ustawienia:** system rozliczeń (opusty albo net-billing), taryfa Enea Operator (G11, G12, G12w, G12as), długość okresu rozliczeniowego (1, 2, 6 lub 12 miesięcy) i dzień dowolnego odczytu rozliczeniowego z faktury.
- **Opusty:** rozliczana jest energia wysłana nie wcześniej niż 365 dni przed dniem odczytu, najstarsza pierwsza. Starsza nadwyżka przepada; tabela pokazuje, ile przepadło, a podsumowanie, ile przepadnie przy najbliższym odczycie. W taryfach dwustrefowych opust może być liczony w strefach albo łącznie.
- **Net-billing:** pobrana energia według cennika, depozyt z cen RCE albo RCEm (z zakładki Net-billing) pokrywa tylko opłatę za energię i jest ważny 12 miesięcy.
- **Strefy:** godziny stref według wyciągu z taryfy Enea Operator; licznik nie zmienia czasu, więc latem strefy są godzinę później na zegarze. Dla G12 można wybrać godziny strefy nocnej.
- **Cennik:** stawki netto z faktury, każdy cennik obowiązuje od podanego dnia. Startowe stawki to dystrybucja Enea Operator 2025 i cena energii 0,50 zł/kWh, do sprawdzenia z fakturą.

- **Magazyn energii:** zakładka **Magazyn energii** symuluje domowy magazyn godzina po godzinie na zaimportowanych danych (pojemność użytkowa, moc, sprawność cyklu): nadwyżka ładuje magazyn, pobór z sieci jest najpierw pokrywany z magazynu. Oba warianty są rozliczane jak w zakładce Rachunek, więc widać oszczędność brutto na rok, zwrot inwestycji (koszt za 1 kWh pojemności z oferty), cykle, tabelę kilku pojemności i pobór z sieci w miesiącach. Magazyn nie jest ładowany z sieci, a zmian wewnątrz godziny dane godzinowe nie pokazują.
- **Porównanie rozliczeń:** zakładka **Porównanie rozliczeń** rozlicza te same dane (ostatnie 12 miesięcy albo cały okres) z tym samym cennikiem w czterech wariantach: opusty, net-billing z depozytem RCE, net-billing z depozytem RCEm oraz net-billing z taryfą dynamiczną (energia pobrana po godzinowej cenie RCE plus marża sprzedawcy). Pokazuje rachunek brutto na rok, różnicę do obecnego systemu i udział energii bez ceny rynkowej. Przycisk pobiera brakujące ceny RCE z PSE dla całego okresu danych.
- **Przesunięcie zużycia:** zakładka **Przesunięcie zużycia** symuluje elastyczny odbiornik (np. bojler, pralka, ładowanie auta): każdego dnia część poboru z wybranych godzin przechodzi na godziny z nadwyżką PV albo na stałe godziny (np. strefę nocną), z limitem mocy. Pokazuje oszczędność na rok, ile energii przesunięto i ile z niej pokryła własna nadwyżka, średnią dobę przed i po oraz rachunki w okresach. Przesuwane jest tylko zużycie, które jest w danych.
- **Prognoza:** dla okresu w toku brakujące godziny do odczytu są brane z tych samych godzin rok, dwa i trzy lata wcześniej (każdy rok to osobny scenariusz, gdy ma co najmniej 90% tych godzin), a okres jest rozliczany jak zwykle, z cenami z najnowszego cennika. Podsumowanie pokazuje średnią i zakres, wykres – pobór i opust (albo koszt energii i depozyt) narastająco z pasem prognozy. Bez danych z poprzednich lat prognoza korzysta ze średniego profilu godzinowego i jest oznaczona jako przybliżona.

## Analiza, faktury i raport

- **Analiza:** zakładka **Analiza** pokazuje dane z zakresu dat wybranego po lewej na czterech wykresach: pobór i oddawanie w miesiącach, mapa godzina × dzień, profil doby (wszystkie dni, robocze albo wolne) i rok do roku (te same miesiące z kolejnych lat), po bilansowaniu albo przed nim.
- **Luki w danych:** pasek stanu pokazuje brakujące godziny i ciągi co najmniej 3 godzin z samymi zerami (zwykle przerwa w zasilaniu albo w pracy licznika); kliknięcie pokazuje listę. Zmiana czasu w marcu i październiku nie jest liczona jako luka.
- **Faktury:** w zakładce **Faktury** wpisz wartości z faktury rozliczeniowej (okres, energia pobrana i wysłana, do zapłaty, kwota brutto). Program porównuje je z danymi i z wyliczonym rachunkiem; różnica ponad 2% jest wyróżniona.
- **Raport PDF:** przycisk *Raport PDF* zapisuje w jednym pliku energię z wybranego zakresu, wykresy, rachunki w okresach, porównanie z fakturami i luki w danych.

## Instalacja

Pobierz najnowsze wydanie z zakładki [Releases](https://github.com/sewep/ProsumentEneaItmTool/releases):

- `ProsumentEneaItmToolSetup_X.Y.Z.exe` – instalator,
- `ProsumentEneaItmTool_X.Y.Z.zip` – wersja bez instalacji (wystarczy rozpakować).

Wymagany jest [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (Windows 10 lub nowszy). Instalator sprawdza jego obecność.

## Dane

Zaimportowane dane są zapisywane w bazie SQLite:

```
%LOCALAPPDATA%\ProsumentEneaItmTool\datastorage.sqlite
```

Wersje do 1.0.5 trzymały bazę w katalogu programu. Przy pierwszym uruchomieniu nowsza wersja kopiuje ją automatycznie do nowego miejsca (stary plik zostaje jako kopia zapasowa).

## Budowanie

Wymagany .NET 10 SDK.

```bash
dotnet build
dotnet test ProsumentEneaItmTool.Tests
dotnet publish ProsumentEneaItmTool/ProsumentEneaItmTool.csproj -c Release -o ./publish
```

Instalator buduje [Inno Setup 6](https://jrsoftware.org/isinfo.php) ze skryptu `SetupBuilder/ProsumentEneaItmToolSetup.iss` (oczekuje plików w `./publish`):

```bash
ISCC /DMyAppVersion=1.1.0 SetupBuilder/ProsumentEneaItmToolSetup.iss
```

Migracje bazy: `dotnet ef migrations add <Nazwa> --project ProsumentEneaItmTool`.

## Wydanie

Wersja jest ustawiana w jednym miejscu – `Directory.Build.props`. Workflow **Build main** buduje i testuje każdy push oraz pull request. Uruchomiony ręcznie (*Run workflow* na `main`) tworzy wydanie `vX.Y.Z` z instalatorem i archiwum zip.
