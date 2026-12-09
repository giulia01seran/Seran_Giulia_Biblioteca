# Proiect Biblioteca

## 1. Întrebarea

Întrebarea 7. Cum influențează descrierea unui tool MCP alegerea corectă?

## 2. Rezultatele

Am folosit toate cele 30 de întrebări din `eval_tools.json` de pe Moodle. Am trimis aceleași întrebări către `llama3.2` prin Ollama, cu temperatura 0 și seed 42. Am păstrat aceleași cinci tool-uri, aceeași ordine și aceleași scheme de parametri. Între configurații am schimbat descrierea fiecărui tool.

O alegere este corectă dacă modelul cere exact tool-ul așteptat. Pentru cele opt întrebări marcate `niciunul`, este corect să nu ceară niciun tool. Programul urmărește numele tool-ului ales. Argumentele și răspunsul final sunt în afara măsurătorii.

| Configurația | Descrierea | Rezultate |
|---|---|---|
| C1 | descrierile existente în server | 22/30 (73,33%) |
| C2 | descrieri minimale, de câte o propoziție | 19/30 (63,33%) |
| C3 | descrieri cu exemple de utilizare | 24/30 (80,00%) |

| Tool așteptat | C1 | C2 | C3 |
|---|---:|---:|---:|
| search_books | 8/8 | 8/8 | 8/8 |
| get_book_details | 5/7 | 3/7 | 7/7 |
| recommend_books | 7/7 | 7/7 | 7/7 |
| niciunul | 2/8 | 1/8 | 2/8 |

Detaliile pentru fiecare întrebare sunt în `ProiectMCP/results.json`. Setul oficial are și întrebări despre genuri, deși `search_books` caută efectiv în titlu și autor. Aici se punctează alegerea conform etichetei din set, chiar dacă pentru unele întrebări catalogul poate întoarce o listă goală.

Pentru a repeta experimentul, pornesc Ollama și rulez din folderul `ProiectMCP`:

```powershell
python evaluate.py --cases eval_tools.json --tools tools.json --variants variants.json --output results.json
```

`tools.json` păstrează răspunsul `tools/list` de dinaintea modificărilor, astfel încât rulările ulterioare folosesc aceeași referință C1.

## 3. Concluzia și implementarea

Am ales C3. Câștigul de două alegeri față de C1 vine din întrebările care cer detalii despre o carte. Aici C3 a obținut 7/7, față de 5/7 la C1. Pentru întrebările care nu cer niciun tool, ambele variante au avut 2/8, deci exemplele nu au redus apelurile inutile în acest test. Rezultatul se referă la modelul și setul folosite.

Am folosit stilul C3 în `Biblioteca/Mcp/LibraryTools.cs` și am adăugat `books_by_year`. Tool-ul primește un an de publicare și întoarce până la 10 cărți publicate în acel an. Pentru demonstrație, pornesc proiectul web Biblioteca cu profilul HTTPS și rulez din rădăcina repository-ului `pwsh -File ProiectMCP/check_tool.ps1`. Scriptul apelează direct tool-ul prin MCP. Pentru 1933 am obținut Maitreyi, iar pentru 9999 am obținut o listă goală.

## 4. Folosirea AI

Am folosit Codex pentru pregătirea programului de evaluare, integrarea tool-ului și redactarea raportului. Modelul local `llama3.2` a făcut alegerile măsurate în experiment.
