# ADR 0026 · Pressupostos anuals i acords d’aprovació

Acceptat. Cada comunitat tria l’inici del seu exercici anual. Els exercicis de la mateixa comunitat no es poden solapar. L’administració prepara l’esborrany i registra la data de la reunió, la data d’efecte dins de l’exercici i la referència de l’acord adoptat per l’assemblea.

Cada desament crea una versió immutable amb autor i instant de registre. L’aprovació copia exactament les partides de l’esborrany desat, amb el nom de categoria d’aquell moment. Una revisió parteix del pressupost vigent i conserva l’aprovació anterior mentre és esborrany. Registrar l’acord de revisió requereix un motiu. La versió esperada i una transacció serialitzada per comunitat protegeixen les edicions simultànies.

Els imports són EUR amb dos decimals. La reserva és opcional i el percentatge admet sis decimals. La reserva es calcula sobre la suma de les partides i s’arrodoneix una vegada al cèntim més proper, amb els empats cap amunt. El gràfic representa cada partida i la reserva sobre el total.

Les derrames extraordinàries es tractaran separadament, amb l’acord, les finques afectades, la regla de repartiment i els venciments. Queda pendent definir la imputació en cas de canvi de titularitat abans d’emetre rebuts.
