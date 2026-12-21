# Roteiros das 8 Missões e Narrativa — GDD v1

> **Documentos base:** [`GDD_HISTORIA.md`](GDD_HISTORIA.md) · [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md) · [`GDD_ESQUELETO.md`](GDD_ESQUELETO.md)
> **Formato das falas:** Diálogos curtos com retrato + onomatopeia vocal (P6/P8). **O Protagonista (*O Calado*) não fala** (P12) — suas reações aparecem em gestos, silêncios e anotações curtas no *Diário de Rastros*.
> **Chefes (P38):** **2 chefes** — Mini-Chefe na M4 (*O Eco da Voz*) + Chefe Final em 2 fases na M8 (*Ancião Kauê* → *Anhangá-Vazio / As Luzes Mortas*). Na M7, o clímax é uma emboscada de elite dos *Sem-Volta* (sem 4º boss exclusivo).
> **Contrato de narrativa:** os fatos canônicos, o calendário de revelações e as regras que o agente juiz confere estão em [`NARRATIVA_CONTRATO.md`](NARRATIVA_CONTRATO.md). Mudou uma fala? Rode o juiz (`story-judge`) e os testes `NarrativeContinuityTests`.
> **Nota (V102):** por decisão do dono, os três chefes podem ser enfrentados fora das missões, desde o começo. As falas e a ordem das missões não mudam.

---

## Elenco Fixo dos Roteiros (8 Personagens Nomeados — P13)

| Personagem | Papel | Zona (`zones.id`) | Onomatopeia / Tom |
|---|---|---|---|
| **O Calado** | Protagonista (silencioso) | Todas | *(silêncio / respiração tensa)* |
| **Ancião Kauê** *(O Velho da Clareira)* | Mestre / Servo oculto da Entidade | `master_clearing` | Voz grave, calma, suspiro pausado |
| **Yara** | Mãe desaparecida (lembrança/ecos) | Prólogo · M4 · M8 | Sussurro suave → eco distorcido |
| **Pajé Jaguara** | Guardião da vila *Animais* | `jaguar_village` | Tom alerta, seco, olhar de caçador |
| **Mascate Tupiara** | Mercador das Cabanas de Troca | Cabanas (M2–M8) | Resmungo prático |
| **Guardiã Araçá** | Líder da vila *Flora / Espinhos* | `thorn_village` | Voz baixa, desconfiada, rápida |
| **Ancião Itajubá** | Guardião da vila *Pedra* (guardião dos contos antigos) | `water_quarry` | Voz rouca, pesada, marcada pela idade |
| **Xamã Iaraçaba** | Guardiã da vila *Estações* | `season_igapo` | Tom solene, cadenciado como chuva |
| **Guardião Moacir** | Guardião da vila *Mortos* | `ancients_edge` | Voz quase sussurrada, serena |

## Conversas Regionais — Fora das Incumbências Ativas

Ao conversar com um morador sem uma fala de missão pendente para aquele personagem, ele comenta uma preocupação da própria região. Essas falas podem ser ouvidas novamente e não iniciam uma incumbência; servem para dar vida às zonas e apontar problemas que podem render conteúdo futuro. O Calado permanece em silêncio. As falas não antecipam a confissão de Kauê nem a forma verdadeira da Entidade.

### Clareira do Mestre — Ancião Kauê
> **Kauê:** “A trilha da Clareira muda com a chuva. Fique atento às marcas no chão; a mata nem sempre devolve pelo mesmo caminho.”

### Aldeia da Onça — Pajé Jaguara
> **Jaguara:** “A corrente mudou junto à ponte. Se a água subir mais, a passagem pode ceder. Não deixe a margem sem vigia.”

### Cabanas de Troca — Mascate Tupiara
> **Tupiara:** “Tenho recebido pedidos de extratos que não consigo atender. As ervas perto da trilha estão sumindo depressa.”

### Vila dos Espinhos — Guardiã Araçá
> **Araçá:** “Os cipós fecharam outra vez a trilha do oeste. Quem conhece cada curva ainda não voltou para contar o que viu.”

### Pedreira das Águas — Ancião Itajubá
> **Itajubá:** “As pedras junto à cachoeira vibram quando a Bruma-Fria desce. A água faz barulho; isso parece vir de baixo.”

### Igapó das Estações — Xamã Iaraçaba
> **Iaraçaba:** “A água cobriu raízes que nunca ficavam submersas. O igapó está mudando depressa, e os bichos já procuram terreno alto.”

### Borda dos Antigos — Guardião Moacir
> **Moacir:** “A terra cedeu perto das ruínas, mas não há pegadas ao redor. Vou observar antes que alguém atravesse por ali.”

---

## Prólogo — A Boca da Noite *(Abertura curta — 1 min)*

> **Clima:** *Boca da Noite* na casa humilde à beira da mata. Os pássaros e grilos calam de repente (*Canto do Silêncio*). *Bruma-Fria* escorre por baixo da porta.
> **Texto de abertura (3 telas curtas):**
> 1. *"Meu pai morreu quando eu ainda era pequeno. Restávamos eu, minha mãe Yara e a Mata-Mãe."*
> 2. *"Na noite em que a mata calou, ela saiu para buscar água no igarapé. Só encontrei o cântaro quebrado e marcas que não pertenciam a bicho nenhum."*
> 3. *"Três dias depois, o Velho da Clareira me encontrou na trilha. Disse que sabia o que levou minha mãe — e que só quem desperta a força da floresta sobrevive à Colheita."*

---

## Missão 1 — O Chamado da Clareira (`m1_clearing`)

- **Zona:** Clareira do Mestre (`master_clearing`) · **Período:** Hora Clara (`day`) · **Duração:** 5–8 min
- **Objetivo:** Treino + escolha de classe
- **Ensina:** Movimento top-down, mira no chão, ataque, esquiva, Seiva/Recarga e save manual na *Fogueira de Pedra*.
- **Recompensa:** Classe elemental + *Amuleto de Osso-e-Cipó* + desbloqueio de `jaguar_village`.

### Diálogo Inicial — Ancião Kauê
> **Kauê:** *(suspiro grave)* "Você caminhou longe sem dizer uma palavra. Eu sei quem você procura. A mata já engoliu gente demais nesta estação."
> **Kauê:** "A cada cinquenta anos, algo antigo desperta sob a floresta. Os antigos chamam de *O Faminto*. Ele se alimenta do medo — e leva primeiro os desprotegidos."
> **Kauê:** "Mas o sangue que corre em você não é comum. Toque o Totem dos Cinco Caminhos e desperte seu elemento."

### Passos Jogáveis
1. Interagir com o **Totem dos 5 Caminhos** → tela **Escolha do Caminho** (*Pedra, Estações, Flora, Mortos* ou *Animais*).
2. **Diálogo Pós-Totem — Ancião Kauê:** assim que desperta o elemento, Kauê orienta o treinamento na clareira:
   > **Kauê:** "O elemento respondeu ao seu sangue. Agora teste essa força antes de sair da clareira."
   > **Kauê:** "Abata os dois **Vultos-Tocados** que rondam a borda da clareira, descanse na **Fogueira de Pedra** se precisar salvar e volte até mim."
3. Treinar golpes e habilidade contra troncos de treino e 2 **Vultos-Tocados** na borda da clareira.
4. Acender a **Fogueira de Pedra** (ensina o **save manual** e ponto de respawn).
5. Falar com Kauê.

### Diálogo Final — Ancião Kauê
> **Kauê:** *(entrega o Amuleto de Osso-e-Cipó)* "Guarde este amuleto. É o sinal de quem aprende comigo. Descanse na Fogueira de Pedra sempre que quiser salvar seu passo."
> **Kauê:** "Os primeiros rastros apareceram na **Aldeia da Onça**. Procure o **Pajé Jaguara** por lá e limpe a margem. E se a mata calar, não olhe para trás."

---

## Missão 2 — Rastros na Margem (`m2_riverbank`)

- **Zona:** Aldeia da Onça (`jaguar_village`) · **Período:** Hora Clara (`day`) · **Duração:** 6–8 min
- **Objetivo:** Coletar pistas + eliminar inimigos
- **Inimigos:** *Vultos-Tocados* + primeiros *Cuspidores de Timbó*.
- **Ensina:** *Bornal*, *Extrato de Sangue-de-Dragão*, *Caldo de Guaraná*, *Cabana de Troca* (Âmbar + *Pergaminho de Benzedura*) e *Dádiva de Vila* (ou *Maestria* se o jogador já for `animals`).
- **Recompensa:** Cabanas abrem + Dádiva/Maestria de *Animais* + desbloqueio de `thorn_village`.

### Diálogo Inicial — Pajé Jaguara
> **Jaguara:** *(tom seco)* "Um garoto com o amuleto da Clareira... Chegou tarde. Três caçadores sumiram ontem perto do rio."
> **Jaguara:** "Recolha o que sobrou dos nossos rastreadores na margem e derrube o bando que tomou a ponte."

### Passos Jogáveis
1. Seguir o marcador/bússola até a margem enfrentando *Vultos-Tocados* e *Cuspidores de Timbó*.
2. **Rastro de Medo #1:** Acampamento rasgado com marcas de garra e urubus-rei circulando acima.
3. Coletar 3 pertences dos caçadores e eliminar os 3 **Cuspidores de Timbó** que tomaram a ponte (os *Vultos-Tocados* rondam a margem como patrulha, sem contar no objetivo; V114).
4. Visitar o **Mascate Tupiara** na **Cabana de Troca** (tutorial rápido de extratos e *Pergaminho de Benzedura*).
5. Retornar ao Pajé Jaguara.

### Diálogo Final — Pajé Jaguara *(primeira semente sutil)*
> **Jaguara:** "Você luta firme. Nas histórias dos antigos, sempre que os sumiços começam pela margem, aparece alguém da Clareira mandando jovens mata adentro."
> **Jaguara:** "Leve esta técnica da nossa aldeia. Vai precisar dela na **Vila dos Espinhos**."

---

## Missão 3 — O Que Sobrou Entre os Espinhos (`m3_thorns`)

- **Zona:** Vila dos Espinhos (`thorn_village`) · **Período:** Boca da Noite (`dusk`) · **Duração:** 7–9 min
- **Objetivo:** Furtividade + escolta curta de sobrevivente
- **Inimigos:** Patrulhas de *Vultos-Tocados* e *Cuspidores de Timbó*.
- **Pressão durante a escolta:** a cada 12 s surge um Vulto-Tocado ou Cuspidor de Timbó aleatório a 6–8 m do coletor, com até 2 caçadores ativos ao redor dele.
- **Falha:** se o coletor morrer, a M3 falha: o protagonista permanece onde está e precisa voltar a pé até a Guardiã Araçá; a incumbência aparece como *Falhou* no Quadro até ele ouvi-la de novo, e então recomeça desde o primeiro objetivo.
- **Recompensa:** **Cabaça de Fumaça** (`smoke_gourd`) + Dádiva/Maestria de *Flora* + desbloqueio de `water_quarry`.

### Diálogo Inicial — Guardiã Araçá
> **Araçá:** *(voz baixa)* "Bom que você não fala — eles ouvem longe entre os cipós. Um dos nossos coletores ficou preso na ravina oeste. Passe pelas sombras e traga ele de volta vivo."

### Passos Jogáveis
1. Infiltrar dois trechos de mata fechada usando cobertura de arbustos para evitar patrulhas.
2. **Rastro de Medo #2:** Antes da ravina, o protagonista encontra um **corpo antigo e dilacerado**, coberto por raízes e *Fungos-Bruma*, usando **um Amuleto de Osso-e-Cipó idêntico ao seu**, porém velho de décadas.
3. Resgatar o coletor encurralado e escoltá-lo até a saída da vila.
4. Mostrar o amuleto antigo à Guardiã Araçá.

### Diálogo Final — Guardiã Araçá
> **Araçá:** *(encara o amuleto corroído)* "Esse osso já estava apodrecendo aqui muito antes de você nascer. Quantos jovens a Clareira já mandou para essa mata?"
> **Araçá:** "Pegue esta **Cabaça de Fumaça**. Se for cercado, estoure no chão e suma. E cuidado na **Pedreira das Águas** — dizem que algo lá em cima imita vozes."

> **Diário de Rastros:** *"Encontrei outro amuleto igual ao meu num corpo velho demais para ser recente. O Mestre nunca falou dos que vieram antes."*

---

## Missão 4 — A Voz na Pedreira (`m4_quarry`) *(Mini-Chefe 1 + Semente dos Contos Antigos)*

- **Zona:** Pedreira das Águas (`water_quarry`) · **Período:** Bruma-Fria (`mist`) · **Duração:** 8–10 min
- **Objetivo:** Travessia + puzzle de pedras-selo + **Mini-Chefe 1: O Eco da Voz**
- **Inimigos:** *Casca-Funda* (novo — blindado), *Vultos-Tocados* e **Mini-Chefe: O Eco da Voz**.
- **Recompensa:** Dádiva/Maestria de *Pedra* + desbloqueio de `season_igapo`.

### Diálogo Inicial — Ancião Itajubá
> **Itajubá:** *(voz rouca)* "A Bruma-Fria tomou a cachoeira alta. Quem sobe ouve a voz de quem já se perdeu chamando pelo nome. Se insistir em ir, alinhe as três pedras-selo na trilha para abrir a gruta."

### Passos Jogáveis
1. Subir as plataformas rochosas enfrentando os primeiros **Casca-Funda** (flanquear ou usar habilidades).
2. **Puzzle curto:** Ativar 3 pedras-selo para desviar a queda d'água e abrir a gruta.
3. A *Bruma-Fria* fecha a gruta; **eco reverberado com a voz de Yara** (*"Filho... estou aqui... por que demorou?"*). No jogo é o diálogo `dlg_m4_echo` (retrato `mother_yara_echo`), tocado uma vez, quando o Eco da Voz desperta; o diário anota: *"Na gruta ouvi a voz de minha mãe me chamando pelo nome. Minha mãe não estava lá."* (V115).
4. **Mini-Chefe 1 — O Eco da Voz:** Primeira projeção física da Entidade (sem revelar sua forma verdadeira — vulto instável de bruma e ilusões). Ao cair, desfaz-se em cinzas e um clarão pálido foge pela fenda.
5. Descer até o Ancião Itajubá.

### Diálogo Final — Ancião Itajubá *(contos ouvidos desde criança — planta a dúvida sem entregar o twist)*
> **Itajubá:** *(olha o Amuleto de Osso-e-Cipó perto da fogueira e franze a testa)* "Espera... eu conheço esse desenho. Eu ouvia os contos antigos sobre isso desde que era criança."
> **Itajubá:** "Meu avô contava que, toda vez que os sumiços voltavam de cinquenta em cinquenta anos, aparecia um velho de manto escuro e cicatriz funda na têmpora, entregando exatamente esse amuleto pros jovens mais fortes da floresta — dizendo que iam caçar o monstro. Nenhum dos meninos dos contos jamais voltou."
> **Itajubá:** *(balança a cabeça, incerto)* "A gente sempre achou que eram só histórias pra assustar criança... ou que o manto e o amuleto passavam de mestre pra mestre. Mas fique atento, garoto."

> **Diário de Rastros:** *"Itajubá ouvia desde criança contos sobre um velho de manto escuro que levava jovens fortes a cada 50 anos. Tradição antiga... ou algo muito pior?"*

---

## Missão 5 — O Peso das Estações (`m5_igapo`)

- **Zona:** Igapó das Estações (`season_igapo`) · **Período:** Tormenta (`storm`) · **Duração:** 7–9 min
- **Objetivo:** Abater **4 Feras-Tortas** nos focos de *Fungo-Bruma* (combate em grupo; V114 — o jogo mantém 4, já validado em playtest)
- **Inimigos:** *Fera-Torta* (novo — veloz), *Casca-Funda*, *Cuspidor de Timbó*.
- **Recompensa:** **Equipamento Raro** + Dádiva/Maestria de *Estações* + evento noturno da M6.

### Diálogo Inicial — Ancião Kauê *(Base — tom calmo, mas apressando o jovem para área mortal)*
> **Kauê:** "Você enfrentou o Eco na Pedreira e voltou inteiro... evoluiu depressa demais. O foco mais fundo agora está no **Igapó das Estações**. Vá sozinho e destrua os brotos da bruma antes que a tormenta piore."

### Passos Jogáveis
1. Entrar no Igapó sob chuva forte (passos na lama); falar com a **Xamã Iaraçaba**.
2. **Rastro de Medo #3:** Três armas antigas fincadas na lama com amuletos partidos — aprendizes anteriores que também foram mandados ao Igapó.
3. Abater as 4 *Feras-Tortas* que guardam os focos pulsantes de *Fungo-Bruma*, em meio a *Casca-Funda* e *Cuspidores de Timbó* (V114).
4. Retornar à Xamã Iaraçaba.

### Diálogo Final — Xamã Iaraçaba *(suspeita cresce, ainda sem prova definitiva)*
> **Iaraçaba:** "Poucos saem vivos daquela parte do igapó. Os velhos contos já diziam: os jovens da Clareira sempre eram mandados pro lugar mais fundo quando começavam a ficar fortes."
> **Iaraçaba:** "Não sei que jogo seu mestre está jogando, mas leve esta relíquia e a força das Estações. Hoje o *Breu* vai cair antes da hora."

---

## Missão 6 — A Noite Sem Nome (`m6_dark_night`) *(Missão Noturna)*

- **Zona:** Igapó / Borda da Clareira *(à noite)* · **Período:** **Breu** (`night`) · **Duração:** 6–8 min
- **Objetivo:** Defender a fogueira principal contra 3 ondas noturnas
- **Inimigos:** **Eco-Faminto** (novo — noturno), *Fera-Torta*, *Vulto-Tocado*.
- **Recompensa:** **Lanterna de Copaíba** (`copaiba_lantern`) + desbloqueio de `ancients_edge`.

### Diálogo Inicial — Mascate Tupiara *(correndo sob a Boca da Noite)*
> **Tupiara:** *(ofegante)* "A mata calou antes da hora! Os *Ecos-Famintos* saíram do igapó imitando voz de gente! O Velho sumiu pro mato no meio da gritaria — segura a fogueira enquanto eu acendo o óleo de copaíba!"

### Passos Jogáveis
1. Defender a fogueira contra **3 ondas no Breu** com visibilidade reduzida.
2. Sobreviver até o amanhecer e receber a **Lanterna de Copaíba**.
3. Na volta à Clareira, **Ancião Kauê** reaparece ileso e calmo, sem um único arranhão, dando uma desculpa fria ("Fui rastrear a origem do ataque."). Quando a luz da Lanterna de Copaíba bate no rosto dele sob o capuz, o protagonista vê claramente a **cicatriz funda na têmpora** — idêntica à dos contos antigos que Itajubá ouvia desde criança. No jogo são 3 linhas de `dlg_m6_outro`: a desculpa, uma **linha de narração** (o capuz e a cicatriz) e a fala de Kauê (V115).

### Diálogo Pós-Ataque — Ancião Kauê *(tensão silenciosa)*
> **Kauê:** *(ajeita o capuz depressa quando a luz da lanterna toca sua cicatriz)* "Você segurou a noite... e trouxe fogo de copaíba. Bom. Então não precisamos esperar mais. Eu encontrei o caminho para o ninho do Faminto atrás da **Borda dos Antigos**. Prepare-se — vou na frente abrir passagem."

> **Diário de Rastros:** *"A cicatriz na têmpora... é a mesma dos contos antigos que Itajubá ouvia quando criança. Ele não explicou onde estava no ataque. Vou segui-lo até o fim."*

---

## Missão 7 — O Caminho dos Sem-Volta (`m7_no_return`)

- **Zona:** Borda dos Antigos (`ancients_edge`) · **Período:** Breu (`night`) · **Duração:** 8–10 min
- **Objetivo:** Travessia no Breu (com Lanterna) + **Emboscada da Guarda de Elite dos Sem-Volta** (tier 5 — sem 4º boss exclusivo)
- **Inimigos:** Todos os 5 tipos em tier 5 (elite corrompida).
- **Recompensa:** **Amuleto da Rasgadura** (`rift_amulet`) + Dádiva/Maestria dos *Mortos* + abertura de `lights_crater`.

### Diálogo Inicial — Guardião Moacir *(posto avançado dos Mortos)*
> **Moacir:** *(sussurro sereno)* "O homem de manto escuro passou por aqui sem olhar para trás. Os mortos desta borda são todos os jovens dos contos antigos — os *Sem-Volta*."
> **Moacir:** "Se vai descer até a cratera, leve a Dádiva dos Mortos. Quebre os guardiões corrompidos que seguram o selo e tome o **Amuleto da Rasgadura**."

### Passos Jogáveis
1. Atravessar as ruínas suspensas usando a **Lanterna de Copaíba** para cortar bolsões de *Bruma-Fria* e revelar pontes/caminhos.
2. **Rastro de Medo #4 (último):** Uma Árvore-Oca coberta por **dezenas de Amuletos de Osso-e-Cipó** de gerações inteiras — a prova silenciosa de séculos de sacrifícios.
3. **Emboscada de Elite:** Sobreviver e derrotar o grupo de elite dos 5 arquétipos (tier 5) protegendo o altar do selo.
4. Recolher o **Amuleto da Rasgadura**, destrancar a descida para a **Cratera das Luzes** e salvar na última **Fogueira de Pedra**.

---

## Missão 8 — As Luzes Mortas (`m8_dead_lights`) *(Clímax Final — Chefe Final em 2 Fases)*

- **Zona:** Cratera das Luzes (`lights_crater`) · **Período:** Breu absoluto (`night`) · **Duração:** 8–10 min
- **Objetivo:** **Chefe Final em 2 Fases** (Mestre → Entidade)

### Cena de Entrada e Confissão — Altar da Cratera
*(O Calado entra na cratera pré-histórica vitrificada com a Lanterna de Copaíba acesa. Perto do altar, caído junto às raízes secas, está o **lenço/colar de sua mãe, Yara** (no mapa, o decal `yara_necklace` ao pé do altar). Ancião Kauê está diante da fenda que pulsa com luzes pálidas e alaranjadas.)*

> **Kauê:** *(vira-se devagar; a calma paternal some de vez)* "Você encontrou o colar dela. Eu precisava que você viesse até a Clareira — o medo traz os jovens mais rápido do que qualquer chamado."
> **Kauê:** "Sua mãe? Deixei que a levassem. Um órfão não tem para onde ir, a não ser para a mão de quem o acolhe." *(V113 — Kauê admite o que fez; o destino de Yara continua em aberto na v1: ninguém diz se ela vive.)*
> **Kauê:** "Olhe onde estamos. Foi aqui que ele caiu do Além-Céu, antes de existir qualquer aldeia nesta floresta. Nos primeiros ataques, há séculos, ele ia me matar. Eu não aceitei morrer. Ofereci minha vida para servi-lo — e enquanto o alimento a cada cinquenta anos, o tempo não me alcança."
> **Kauê:** *(sorriso frio)* "Os contos que os velhos contam às crianças? Todos eles falam de mim. Só existe uma ameaça real para o meu senhor: jovens com o sangue elemental da mata, capazes de crescer e matá-lo. Por isso eu os encontro cedo, marco com o amuleto... e os mando mata adentro, longe, **antes** que fiquem fortes demais." *(O-2: alinha a confissão às pistas, os jovens morrem espalhados pelas zonas.)*
> **Kauê:** *(ergue o cajado para a fenda luminosa)* "Eu ofereço mais um Escolhido, meu senhor! Tome o medo dele e me mantenha vivo!"

*(Silêncio pesado. A fenda pulsa, mas o jovem não recua — pega o colar da mãe, ergue a Lanterna de Copaíba e empunha sua arma.)*

> **Kauê:** *(voz quebrando em fúria)* "Você desconfiou... e ficou forte longe dos meus olhos. Pois então eu mesmo acabo com você antes que seja tarde!"

*(No jogo: `dlg_m8_confession`, 8 linhas — 6 de Kauê com o retrato `master_kaue_revealed` e 2 de narração, a do colar no altar e a do jovem que o pega; V115.)*

### Fase 1 — Chefe Final: Ancião Kauê (`master_kaue`)
- **Combate:** Kauê usa versões corrompidas dos elementos (ondas de pedra, rajadas de espinhos, recuo em cinzas).
- **Transição:** Ao cair de joelhos, Kauê implora: *"Meu senhor... eu servi por séculos... me cure... me mantenha vivo!"* Um feixe súbito das **Luzes Mortas** sai da cratera e reduz Kauê a cinzas — a Entidade descarta servos que falham. No jogo é o diálogo `dlg_m8_fall` (2 linhas: o apelo e uma linha de narração), tocado ao derrotar `master_kaue`, antes de `void_anhanga` assumir (V115).

### Fase 2 — Chefe Final: Anhangá-Vazio / As Luzes Mortas (`void_anhanga`)
- **Etapa 2A (Metamorfose do Medo):** A Entidade emerge mudando de forma entre pesadelos da floresta e ecoando a memória de Yara para tentar paralisar o jovem. O jogador usa a **Lanterna de Copaíba** e ataques elementais para quebrar as ilusões.
  - **As 3 formas do medo (D18, aprovado em 25/11/2026):** (A) **onça gigante de raízes e sombra** — o medo da mata; (B) **a mãe que não é a mãe** — uma figura de Yara de costas que se vira e não tem rosto; (C) **o homem de manto** — uma silhueta enorme de capuz coberta de amuletos, o medo da traição. Cada forma é quebrada pela luz e volta à massa metamórfica antes da próxima.
- **Etapa 2B (Forma Verdadeira):** A casca se abre expondo **As Luzes Mortas** — feixes e esferas de energia incompreensível. O jovem combina sua classe e as Dádivas das Vilas para destruir o núcleo. Ao cair, `void_anhanga` deixa cair o talismã relíquia **Núcleo das Luzes Mortas** (`dead_lights_core`, Tier 5).

### Epílogo — O Nascer de Kuaracy *(2 cartões + Créditos + cena pós-créditos)*
1. Com o golpe final, **As Luzes Mortas** implodem em silêncio absoluto. A *Bruma-Fria* se dissipa por toda a Mata-Mãe. *Legenda: "As Luzes Mortas se apagaram sem um único som. A Bruma-Fria soltou a Mata-Mãe, e a mata voltou a respirar."*
2. O primeiro raio de **Kuaracy** (o sol) desce sobre a cratera. O Calado retira o *Amuleto de Osso-e-Cipó* do pescoço, deixa-o quebrado na rocha vitrificada, guarda o colar da mãe junto ao peito e sobe de volta à floresta viva. *Legenda: "Kuaracy desceu sobre a cratera. Deixei o Amuleto de Osso-e-Cipó quebrado na rocha e guardei o colar de minha mãe junto ao peito. Então subi de volta à floresta viva."*
3. **Créditos finais** (`CreditsScene`).
4. *(Cena pós-créditos — gancho para a v2)*: Muito fundo sob a rocha rachada da cratera, na escuridão total, uma única faísca pálida pisca por meio segundo... e se apaga. Em seguida surge o aviso: *"O Sono Fundo nunca dura para sempre."* / *"Continua..."*

---

> **Epílogo e Créditos no jogo (V115):** `EpilogueScene` (cartões 1–2 com `ui_epilogue_scenes`) → `CreditsScene` (créditos rolantes) → `EpilogueScene` (cartão 3 pós-créditos com a faísca desenhada por código e o gancho *"O Sono Fundo nunca dura para sempre. / Continua..."*). Aparece ao concluir a última missão principal e devolve o jogador à cratera em paz (arenas de `master_kaue` e `void_anhanga` suprimidas, O-1).

---

## Tabela-Resumo para Cadastro no SQLite (Chaves em Inglês — P42)

| Mission ID (`missions.id`) | Display Name (PT-BR) | Zone ID (`zones.id`) | Time of Day | Boss ID | Unlocks |
|---|---|---|---|---|---|
| `m1_clearing` | O Chamado da Clareira | `master_clearing` | `day` | — | `jaguar_village` + Class |
| `m2_riverbank` | Rastros na Margem | `jaguar_village` | `day` | — | `thorn_village` + Shops + `animals` gift/mastery |
| `m3_thorns` | O Que Sobrou Entre os Espinhos | `thorn_village` | `dusk` | — | `water_quarry` + `smoke_gourd` + `flora` gift/mastery |
| `m4_quarry` | A Voz na Pedreira | `water_quarry` | `mist` | `voice_echo` | `season_igapo` + `stone` gift/mastery |
| `m5_igapo` | O Peso das Estações | `season_igapo` | `storm` | — | Night event + `seasons` gift/mastery |
| `m6_dark_night` | A Noite Sem Nome | `season_igapo` | `night` | — | `ancients_edge` + `copaiba_lantern` |
| `m7_no_return` | O Caminho dos Sem-Volta | `ancients_edge` | `night` | *(Elite Ambush)* | `lights_crater` + `rift_amulet` + `dead` gift/mastery |
| `m8_dead_lights` | As Luzes Mortas | `lights_crater` | `night` | `master_kaue` + `void_anhanga` | v1 Ending |
