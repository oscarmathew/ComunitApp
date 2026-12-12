# ADR 0030 · Categories dels extractes i resum d’assemblea

El pilot farà servir extractes CSV i Excel. En confirmar una nova despesa,
l’administració pot desar una categoria per a l’emissor indicat pel banc o
pel concepte complet si la fila no té emissor. Els perfils de CSV i Excel
admeten una columna opcional d’emissor. Les claus d’emissor i de concepte
són independents i normalitzen les majúscules i els espais. Una etiqueta
massa genèrica es pot deixar sense regla. Una nova confirmació amb l’opció de recordar activa la nova
categoria i conserva el registre anterior.

En preparar una alta, la regla omple la categoria i l’administrador la pot
canviar abans de confirmar. Si encara no hi ha regla, les files d’extracte
incorporades o vinculades abans poden oferir una proposta quan coincideixen
en emissor o concepte i tenen una categoria comuna. Si hi ha categories diferents, l’elecció és manual.
La regla i la despesa es desen en una única transacció. Les comprovacions
d’import, divisa, duplicats i permisos també s’apliquen quan hi ha proposta.

El resum d’assemblea mostra la comunitat, el període inclusiu, el filtre de
concepte si s’ha aplicat, i el nombre i l’import de les despeses per categoria.
El servidor agrega totes les files filtrades amb el mateix criteri que el
detall i conserva els decimals exactes. El navegador permet imprimir el
resum o desar-lo com a PDF. El CSV continua exportant el detall.

El saldo de tancament s’incorporarà quan es defineixi com identificar-lo
als extractes del pilot. La suma de les despeses registrades és una dada
del registre de despeses.
