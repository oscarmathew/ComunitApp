# ADR 0044 · Detecció assistida del format dels extractes

Estat: implementat. 15 de desembre de 2026.

## Context

Cada banc exporta CSV o Excel amb capçaleres, separadors, formats de data i de
decimals diferents, i de vegades amb files de títol abans de les dades. Demanar
sempre totes les columnes a mà és feixuc. Els ADR 0018 i 0019 descartaven la
«detecció silenciosa»; aquest ADR la refina sense contradir-ne l'esperit.

## Decisió

- La detecció és una **proposta explícita**: l'operador tria el fitxer, el servidor
  en llegeix una mostra i retorna un mapping suggerit, el nivell de confiança
  (`high`, `medium`, `low`, `none`), les capçaleres, les primeres files i advertències.
  El formulari es pre-omple i l'operador el pot editar. Mai s'importa, es desa ni
  es crea res com a conseqüència de la detecció; el flux de revisió i la confirmació
  EUR dels ADR 0016/0017/0019 no canvien.
- L'heurística és **pura i no depèn de cap banc** (`StatementLayoutSuggester`, a
  Application). Reconeix paraules de capçalera en català, castellà i anglès i,
  si no n'hi ha, la forma dels valors: format de data, separador decimal,
  columnes de càrrec i abonament i dates serials d'Excel. Les advertències
  (`statement.suggest.*`) expliquen què cal revisar.
- `StatementMapping.SkipRows` indica quantes files no buides s'ignoren abans de
  la capçalera (màxim 1.000), per saltar els títols del banc. Només es serialitza
  quan és major que 0, de manera que el hash de mapping i els lots existents no
  canvien. Les columnes del mapping continuen sent 0-based; només el formulari és 1-based.
- Endpoint `POST bank-accounts/{accountId}/statement-layout`: multipart amb `file`
  i `sheetId` opcional, CSRF, límit de 2 MiB, només `.csv` i `.xlsx`, compte
  autoritzat abans de llegir i cap escriptura. Els errors de lectura es retornen
  com a validació (`statement.suggest.*`).
- **Plantilla de reserva**: si el fitxer del banc no es pot llegir, l'operador
  descarrega una plantilla CSV amb format fix (`;`, `yyyy-MM-dd`, `.`, columnes
  Data, Concepte, Import, Referència), hi copia els moviments i l'importa amb
  «Utilitza el format de la plantilla». La plantilla viu al frontend i una prova
  d'API verifica que es llegeix amb el mapping corresponent.
- La detecció s'executa en triar fitxer, compte o full (Excel requereix full
  expressament triat), però no si l'operador ha aplicat un perfil o la plantilla;
  sempre es pot tornar a demanar amb «Detecta el format». Les respostes d'una
  selecció anterior s'ignoren.

## Límits i pendents

- Els perfils de versió 2 conserven les files inicials ignorades. Per recuperar aquest valor en un perfil antic cal desar un perfil nou.
- Els separadors de milers s'accepten només en forma estricta (`1.234,56`, `1,234.56`, `1.234.567`):
  grups de 3 xifres amb el separador contrari al decimal. Un sol grup sense decimals (`1.234`) és
  ambigu i es rebutja per fila.
- El CSV es llegeix com a UTF-8 (amb BOM opcional). Si no és UTF-8 vàlid es reintenta com a
  Windows-1252; els bytes no definits d'aquesta codificació es rebutgen amb `statement.encoding.invalid`.
- No hi ha interpretació de format visual d'Excel ni detecció de diverses taules per full.

## Verificació

Proves unitàries de l'heurística (capçaleres multilingües, formes de valor, dates
serials, càrrec/abonament, avisos), de mostreig CSV/XLSX, de `SkipRows` i de la
plantilla; prova HTTP/PostgreSQL de CSRF, extensió, full, aïllament entre comunitats
i que no es desa res; proves Angular d'omplir el formulari, `skipRows` només si és
major que 0, descart de respostes antigues, errors, perfils i plantilla.
En navegador s’ha verificat la detecció d’un CSV amb dues files de títol, el desament i la reutilització del perfil, la importació i l’eliminació de l’extracte pendent.
