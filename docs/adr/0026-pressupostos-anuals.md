# ADR 0026 · Pressupostos anuals i acords d’aprovació

Acceptat. Cada comunitat tria l’inici del seu exercici anual. Els exercicis de la mateixa comunitat no es poden solapar. L’administració prepara l’esborrany i registra la data de la reunió, la data d’efecte dins de l’exercici i la referència de l’acord adoptat per l’assemblea.

Cada desament crea una versió immutable amb autor i instant de registre. L’aprovació copia exactament les partides de l’esborrany desat, amb el nom de categoria d’aquell moment. Una revisió parteix del pressupost vigent i conserva l’aprovació anterior mentre és esborrany. Registrar l’acord de revisió requereix un motiu. La versió esperada i una transacció serialitzada per comunitat protegeixen les edicions simultànies.

Els imports són EUR amb dos decimals. La reserva és opcional i el percentatge admet sis decimals. La reserva es calcula sobre la suma de les partides i s’arrodoneix una vegada al cèntim més proper, amb els empats cap amunt. El gràfic representa cada partida i la reserva sobre el total.

Les derrames extraordinàries es tractaran separadament, amb l’acord, les finques afectades, la regla de repartiment i els venciments. Queda pendent definir la imputació en cas de canvi de titularitat abans d’emetre rebuts.

## Preparació de l’exercici següent

L’assistent proposa el dia següent al final del darrer exercici desat. Si
hi ha un exercici que acaba just abans de l’inici triat, es pot copiar la
seva última versió aprovada abans de seleccionar partides manualment. Es
reutilitzen els imports i el percentatge de reserva opcional. Es comproven
les categories per identificador i s’avisa si alguna ja no està disponible.

La comparativa utilitza les despeses registrades entre l’inici de l’exercici
anterior i el menor entre el seu final i la data local de la comunitat.
S’indica si el període és parcial. No s’extrapolen imports. Cada substitució
i la inclusió de partides imprevistes són explícites. La còpia queda en
memòria fins a desar un esborrany nou, sense traslladar l’acord d’aprovació,
els rebuts o els moviments bancaris.

## Informe d’assemblea

L’informe correspon a una versió desada concreta. Identifica la comunitat,
l’exercici, la versió i l’estat. Un esborrany continua pendent d’aprovació.
El document mostra l’acord i la data d’efecte només per a versions aprovades.

La comparativa utilitza l’última versió aprovada de l’exercici immediatament
anterior i agrupa les categories per identificador. El pes de cada partida
inclou la reserva al denominador. La variació resta al pressupost seleccionat
l’import aprovat anterior i tracta les partides absents com a zero. La
despesa registrada es mostra en una columna independent, des de l’inici
anterior fins a la data local de generació o el final anterior si ja ha
acabat. No s’hi suma la dotació de reserva. Sense aprovació anterior es
presenta el pressupost sol. Un error de consulta impedeix imprimir un
informe incomplet.

La impressió i el desament com a PDF fan servir el navegador. No es
persisteix el document ni s’envia a cap servei extern.
