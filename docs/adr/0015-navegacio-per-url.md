# ADR 0015 · Navegació per URL i historial del navegador

Estat acceptat. 8 de desembre de 2026.

## Decisió

Angular Router gestiona l'historial real de navegació. La shell conserva la
composició standalone i els blocs deferits; una ruta arrel sense component
admet paràmetres de consulta per community, section, view, record i panel.
Les URLs són recuperables en entrar directament, recarregar, anar enrere i
endavant. Les rutes desconegudes retornen a l'arrel.

AppNavigation és un adaptador de presentació proveït per la shell. Delega a
Router i Location; no reimplementa popstate ni manté una pila paral·lela de
pantalles. Publica l'estat a partir de NavigationEnd. Les funcions dels
components expressen la secció, el detall o el panell que cal obrir.
Les vistes standalone poden funcionar sense l'adaptador; les proves de
navegació l'injecten amb el Router real i Location de proves.

Els botons Torna/Cancel·la recuperen l'entrada pare quan coincideix amb el
destí esperat. Una entrada directa disposa d'un destí pare local substituint
l'entrada actual. No afegeixen bucles entre consulta i formulari.

## Context, seguretat i formularis

La URL conté identificadors i selectors de vista. No hi ha noms, correus,
imports, coeficients, motius, contrasenyes ni esborranys en query/history.state.
L'estat del navegador només conserva l'URL pare, a més de metadades del Router.
En recarregar una fitxa es torna a llegir el registre a l'API; no es confia en
objectes serialitzats pel client ni es requereix que el registre sigui a la
pàgina actual de la taula. Les respostes antigues s'ignoren en canviar de ruta,
comunitat o destruir el component.

La restauració valida comunitat i secció contra les capacitats de la sessió.
L'API continua sent l'autoritat de permisos i tenant en cada lectura/escriptura.
Una URL no concedeix permisos. Canviar de comunitat descarta detalls/panells;
anar enrere recupera el context anterior si continua autoritzat. Sortir de la
sessió neteja la ruta activa i la shell no renderitza dades sense autenticació.

Restaurar una vista mai no desa ni repeteix una operació. Els formularis es
reomplen amb dades llegides del servidor i només es desen amb l'acció explícita.
Els esborranys no desats no es recuperen de l'historial. Els controls de llista
es conserven mentre viu el component; cerca/pàgina no formen part de la URL.
Els permisos de consulta i l'abast del futur portal es mantenen als ADR 0002/0007.

## Verificació

Proves amb Router i Location: enrere/endavant, destí pare sense bucles,
entrada directa, canvi de comunitat i sortida de sessió. Les proves de shell
comproven que una URL de configuració no habilita administració a un membre.
Chromium comprova vistes i formularis, recàrrega de detalls, context, els
botons explícits i el mateix recorregut en viewport mòbil.
