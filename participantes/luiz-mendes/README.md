# Entrega — luiz-mendes

Este documento cobre a entrega do módulo de Beneficiários: o que foi corrigido no código base,
as decisões tomadas ao longo do caminho, como usei IA no processo, e as respostas às perguntas
de compreensão do desafio.

## 1. Resumo da entrega

Reescrevi o módulo de Beneficiários seguindo o padrão já estabelecido pelo módulo de Planos
(entidade rica, camada de serviço própria, DTOs dedicados, tratamento de erro centralizado).
Implementei os três endpoints que faltavam (`GET /beneficiarios/{id}`, `PUT /beneficiarios/{id}`,
`DELETE /beneficiarios/{id}`), corrigi a unicidade de CPF sob concorrência (índice único no banco

- tratamento de `DbUpdateException`, em vez de uma checagem prévia sem proteção real), adicionei
  exclusão lógica, validação completa de CPF (dígito verificador e sequência repetida), validação
  de `data_nascimento` e de `plano_id` existente, e paginação com filtros combináveis por `status`
  e `plano_id` na listagem. No frontend Angular implementei a parte de Beneficiários do zero
  (listagem, filtros, paginação, formulário de cadastro/edição), seguindo o mesmo padrão de
  `planos/` (signals, `HttpClient` isolado num serviço, tratamento de erro centralizado).

Não implementei autenticação/autorização nem testes de frontend automatizados — a `SPEC.md` não
exige nenhum dos dois e o prazo foi direcionado para fechar o backend com cobertura de teste
completa, que é onde a especificação é mais explícita sobre o que é avaliado.

---

## 2. Decisões

### 2.1 Defeitos que encontrei no código base

**1. Unicidade de CPF sem proteção real sob concorrência**

- **Onde:** `base/backend-dotnet/src/Desafio.Api/Controllers/BeneficiariosController.cs`
  (versão original) e `Infraestrutura/AppDbContext.cs`.
- **O que estava errado:** o controller fazia `_db.Beneficiarios.Any(b => b.Cpf == ...)` antes de
  inserir, e um comentário afirmava que "a garantia de unicidade é o índice único da tabela" — mas
  esse índice não existia no `OnModelCreating` para `Beneficiario` (só `Plano.Nome` e
  `Plano.CodigoRegistroAns` tinham). Era um check-then-act puro.
- **Como percebi:** lendo `AppDbContext.OnModelCreating` ao comparar com o padrão de `Plano`, e
  confirmando com um teste novo que dispara duas criações simultâneas via `Task.WhenAll`.
- **Como corrigi:** adicionei `entidade.HasIndex(b => b.Cpf).IsUnique()` (migration
  `AdicionaExclusaoLogicaEIndiceCpfEmBeneficiarios`) e um `catch (DbUpdateException)` em
  `BeneficiarioServico.SalvarAsync` que reconhece o SQLSTATE `23505` (violação de unicidade do
  Postgres) e converte em `ConflitoException` → 409 — a mesma técnica que `PlanoServico` já usava
  para nome/código de plano.
- **O que quebraria em produção:** duas requisições de cadastro com o mesmo CPF chegando na mesma
  janela de milissegundos (duplo clique no botão salvar, retry automático de app com conexão
  instável, duas pessoas do RH cadastrando o mesmo funcionário ao mesmo tempo) resultariam em dois
  beneficiários com o mesmo CPF na tabela — cobrança duplicada, conflito de plano, relatório de
  auditoria errado.

**2. Modelo anêmico e binding direto da entidade no `[FromBody]`**

- **Onde:** `Dominio/Beneficiario.cs` e `Controllers/BeneficiariosController.cs`.
- **O que estava errado:** `Beneficiario` era uma classe com getters/setters públicos sem
  validação nenhuma, e o controller recebia `Beneficiario beneficiario` direto do corpo da
  requisição — ou seja, se o cliente mandasse `id`, `status` ou `data_cadastro` no JSON, esses
  campos tinham efeito, violando a SPEC 2.3 (esses campos são responsabilidade do servidor).
- **Como percebi:** comparando com `Dominio/Plano.cs` (construtor privado + `DefinirDados` +
  setters privados) e relendo a SPEC 2.3.
- **Como corrigi:** reescrevi `Beneficiario` como entidade rica (construtor privado, validação
  acumulando todos os erros antes de lançar) e criei `BeneficiarioRequest`/
  `BeneficiarioAtualizacaoRequest` em `Api/Contratos/BeneficiarioContratos.cs` — DTOs próprios que
  simplesmente não têm campo para `id`/`status`/`data_cadastro` (na criação) nem `cpf` (na
  atualização).
- **O que quebraria em produção:** qualquer cliente (malicioso ou com um bug) poderia forjar
  `status: "ATIVO"` ou um `id` específico na criação, ou trocar o CPF de um beneficiário existente
  num `PUT`, contornando toda a regra de negócio.

**3. Chamada bloqueante dentro de método `async`**

- **Onde:** `Controllers/BeneficiariosController.cs` (versão original).
- **O que estava errado:** `_db.Beneficiarios.Any(...)` era chamado sem `Async`/`await` dentro de
  uma action `async`, violando literalmente a SPEC seção 7.
- **Como percebi:** leitura direta do código, comparando com o padrão assíncrono do resto do
  projeto.
- **Como corrigi:** troquei por `AnyAsync` em `BeneficiarioServico.GarantirCpfDisponivelAsync`.
- **O que quebraria em produção:** chamada síncrona bloqueando uma thread do pool de threads do
  ASP.NET Core sob carga — em volume real, esgota o pool e degrada o throughput de toda a API, não
  só desse endpoint.

**4. Listagem sem paginação/envelope e sem tempo constante por item**

- **Onde:** `Controllers/BeneficiariosController.cs` (versão original).
- **O que estava errado:** `GET /beneficiarios` devolvia um array cru (sem o envelope `{dados,
pagina, tamanho, total}` da SPEC) e, pior, fazia `ToListAsync()` e depois, para cada item, um
  `_db.Planos.FindAsync(b.PlanoId)` num loop — uma ida ao banco por item na prática, mascarada por
  um comentário que citava o cache do `FindAsync` como se isso resolvesse o requisito de "tempo
  constante" da SPEC.
- **Como percebi:** 4 dos 15 testes originais falhavam com `"target element has type 'Array'"`
  (esperavam o envelope), e a leitura do loop de `FindAsync` deixou claro que o comentário estava
  enganoso.
- **Como corrigi:** `BeneficiarioServico.ListarAsync` faz `CountAsync` + `Skip/Take` (duas
  consultas fixas, não uma por item), ordenado por `DataCadastro, Id` para paginação estável. A
  resposta só expõe `plano_id` (confirmado pelo exemplo da SPEC seção 3), então nem precisei de
  `Include`/join.
- **O que quebraria em produção:** com centenas ou milhares de beneficiários, cada `GET` de
  listagem geraria uma consulta ao banco por linha da página — latência crescendo linearmente com
  o tamanho dos dados, não da página.

**5. Nenhuma validação de CPF além do tamanho, CPF duplicado como 400, status code errado na criação**

- **Onde:** `Dominio/Beneficiario.cs` e `Controllers/BeneficiariosController.cs` (versão
  original).
- **O que estava errado:** não validava dígito verificador nem sequência repetida
  (`00000000000` passava); CPF duplicado devolvia `BadRequest("CPF ja cadastrado")` — texto solto,
  fora do formato `ErroResponse` da API, e com status 400 em vez de 409; a criação devolvia
  `Ok(200)` em vez de `Created(201)` com header `Location`.
- **Como percebi:** SPEC 4.1 (validação de CPF) e SPEC 2.3 (status codes esperados), confirmado
  por testes vermelhos na suíte original.
- **Como corrigi:** `Dominio/ValidadorDeCpf.cs` novo (formato, dígito verificador com o mesmo
  algoritmo do gerador de CPF dos testes, rejeição de sequência repetida); CPF duplicado agora
  lança `ConflitoException` (409) no formato `ErroResponse` padrão; `Criar` no controller devolve
  `CreatedAtAction` (201 + `Location`).
- **O que quebraria em produção:** CPFs inválidos entrando no cadastro corrompem qualquer
  integração posterior que dependa de CPF real (folha de pagamento, plano de saúde, relatórios
  regulatórios).

**6. Corrida entre excluir um Plano e salvar um Beneficiário apontando para ele**

- **Onde:** `Aplicacao/BeneficiarioServico.cs` (`GarantirPlanoExisteAsync`/`SalvarAsync`) e a
  migration `AdicionaTrigger_PlanoAtivoParaBeneficiarios`.
- **O que estava errado:** a checagem de "o plano existe e não está excluído" era feita antes de
  salvar (`GarantirPlanoExisteAsync`), mas, como a exclusão de Plano é lógica (só marca
  `ExcluidoEm`, não apaga a linha), uma foreign key comum não bloqueia nada — a linha do plano
  continua existindo fisicamente. Se um `DELETE /planos/{id}` (exclusão lógica) e um
  `POST`/`PUT /beneficiarios` apontando pra esse mesmo plano acontecessem quase ao mesmo tempo, o
  beneficiário podia ser salvo referenciando um plano já excluído, sem nenhum erro — o mesmo tipo
  de check-then-act do defeito #1, só que para Plano em vez de CPF.
- **Como percebi:** revisão do código já corrigido, comparando o mesmo padrão de proteção que
  havia sido aplicado ao CPF (índice único + captura de erro do banco) com o que existia para
  Plano (só a checagem prévia, sem nenhuma garantia real por trás).
- **Como corrigi:** criei um gatilho (`trigger`) no próprio Postgres
  (`verificar_plano_ativo_beneficiario`) que recusa qualquer `INSERT`/`UPDATE` de Beneficiário
  cujo `plano_id` aponte para um plano inexistente ou excluído, na mesma transação do
  `SaveChangesAsync` — o `BeneficiarioServico` reconhece esse erro (código `PL001`) e devolve
  `422`, mesmo espírito da unicidade de CPF. Escrevi um teste
  (`Inserir_beneficiario_direto_no_banco_com_plano_excluido_deve_ser_recusado_pelo_gatilho`) que
  insere direto via SQL, contornando de propósito a checagem prévia da aplicação, pra provar que
  a garantia real está no banco e não só no código C#.
- **O que quebraria em produção:** um plano sendo descontinuado exatamente no momento em que
  alguém está cadastrando ou movendo um beneficiário para ele resultaria num beneficiário "órfão"
  referenciando um plano inativo — inconsistência de cobrança e relatório, o mesmo risco do
  defeito #1, só que para a integridade referencial em vez da unicidade.

**7. `PlanosLista` (frontend) quebra ao clicar em "Recarregar" — `NG0203`**

- **Onde:** `frontend-angular/src/app/planos/planos-lista.ts`. Este é o componente de referência
  do desafio (a parte de Planos que já "funciona"), não algo que eu escrevi — só encontrei ao
  testar a aplicação inteira no navegador antes de fechar a entrega.
- **O que estava errado:** `carregar()` chamava `.pipe(takeUntilDestroyed())` sem passar um
  `DestroyRef` explícito. Isso só funciona quando a chamada acontece dentro do contexto de
  injeção do Angular — o que é verdade na primeira chamada, feita direto do `constructor()`, mas
  deixa de ser verdade na segunda chamada em diante, feita pelo `(click)="carregar()"` do botão
  "Recarregar". Resultado: clicar em "Recarregar" lança `NG0203` (`inject() must be called from
  an injection context`) e a lista de Planos trava permanentemente em "Carregando planos...".
- **Como percebi:** testando a aplicação de ponta a ponta no navegador (não só via `curl`/testes
  automatizados) depois de terminar o módulo de Beneficiários — o clique em "Recarregar" é a
  única forma de disparar o bug, então nenhum teste de backend o pegaria.
- **Como corrigi:** capturei `private readonly destroyRef = inject(DestroyRef)` no corpo da
  classe (contexto de injeção garantido, porque é inicializado durante a construção) e passei
  explicitamente para `takeUntilDestroyed(this.destroyRef)`. Os componentes de Beneficiários que
  eu escrevi (`beneficiarios-lista.ts`, `beneficiario-formulario.ts`) já seguiam esse padrão desde
  o início — conferi para não ter deixado o mesmo problema em código novo.
- **O que quebraria em produção:** qualquer usuário que clicasse em "Recarregar" na tela de
  Planos veria a lista travar sem nenhuma mensagem de erro visível — parece que a aplicação
  simplesmente parou de responder.

### 2.2 Pontos em que a especificação não definiu o comportamento

**1. Tamanho de página padrão quando `tamanho` não é informado**

- **O que a spec não define:** a SPEC seção 3 diz que o padrão é 10, mas não deixa claro se isso é
  normativo ou só um exemplo do envelope de resposta.
- **O que decidi:** segui o teste público (`tamanho` ausente → 20), documentado na seção 2.3
  abaixo como inconsistência.
- **Por quê:** a suíte de testes pública é o contrato mais concreto e verificável que existe; a
  SPEC nesse ponto parece desatualizada.
- **O que eu consideraria se fosse decidir diferente:** se a SPEC fosse a fonte de verdade
  contratual (ex.: um cliente externo já integrado esperando 10), eu seguiria a SPEC e ajustaria o
  teste, com o mesmo tipo de justificativa que usei para a regra do INATIVO.

### 2.3 Inconsistências que percebi

**1. Beneficiário INATIVO "congelado" (SPEC) vs. teste que espera alteração de dado cadastral sem
mudar o status**

- **A spec diz (seção 2.3):** "Beneficiário com status `INATIVO` é um registro congelado: seus
  dados cadastrais não podem ser alterados, e uma tentativa de alteração responde `409`. A
  mudança de `status` continua permitida."
- **O teste (original) espera:** `Atualizar_dados_de_beneficiario_inativo_deve_devolver_200`
  semeava um beneficiário `INATIVO`, mudava `nome_completo` mantendo `status: "INATIVO"` e
  esperava `200` com o nome alterado — exatamente o caso que a SPEC diz que deveria dar `409`.
- **Segui:** a SPEC ao pé da letra. Ajustei o teste (renomeado para
  `Atualizar_reativando_beneficiario_inativo_deve_alterar_dados_e_devolver_200`, cobrindo a
  transição INATIVO→ATIVO com mudança de nome) e acrescentei dois testes novos:
  `Atualizar_dado_cadastral_mantendo_inativo_deve_devolver_409` e
  `Atualizar_so_o_status_de_beneficiario_inativo_deve_devolver_200`, cobrindo os dois lados da
  regra.
- **Por quê:** a regra de "registro congelado" é mencionada de forma explícita e deliberada na
  SPEC (com a exceção clara de mudança de status), enquanto o teste original parecia ter sido
  escrito antes da SPEC existir, ou por descuido — e o próprio README do desafio avisa que esse
  tipo de divergência pode acontecer e que percebê-la vale pontos.

### 2.4 Decisões técnicas

- **Serviço `BeneficiarioServico` espelhando `PlanoServico`** em vez de inventar uma estrutura
  nova: mesmo padrão de checagem prévia + `catch (DbUpdateException)`, mesmo estilo de exceções de
  domínio. Reduz a chance de inconsistência de padrão dentro do mesmo projeto.
- **Resposta da API expõe só `plano_id`, não um objeto de plano aninhado** — confirmado pelo
  exemplo de envelope da SPEC seção 3. Isso evitou qualquer `Include`/join na consulta de
  listagem e empurrou a resolução do nome do plano para o frontend, que já carrega a lista de
  planos via `PlanoServico`.
- **Frontend sem Angular Router para alternar entre lista e formulário** — o projeto não tinha
  nenhuma rota configurada, e trazer o Router só para duas telas inflaria escopo sem necessidade
  (coerente com a SPEC seção 9 dizendo que o escopo do frontend é pequeno de propósito).
  `beneficiarios-pagina.ts` guarda um `signal` de modo (`lista`/`formulário`) e alterna entre os
  dois componentes filhos.
- **Confirmação de exclusão inline em vez de `window.confirm()`** — a primeira versão usava o
  dialog nativo do navegador; troquei por um `signal` (`confirmandoExclusaoId`) que substitui os
  botões "Editar"/"Excluir" da linha por "Sim"/"Não", porque percebi no teste manual que um dialog
  nativo trava qualquer inspeção/automação da página, além de ser inconsistente com o resto da
  tela (que já trata todos os seus estados via signal).
- **`large_client_header_buffers 4 32k;` no `nginx.conf`** — achado à parte, sem relação com a
  SPEC: ao abrir `localhost:4200`, o nginx devolvia 400 "Request Header Or Cookie Too Large",
  porque cookies não são isolados por porta e o navegador manda pro `localhost:4200` os cookies de
  qualquer outro projeto local rodando em `localhost`. Vale mencionar caso o avaliador tenha o
  mesmo problema ao testar localmente.

### 2.5 O que ficou de fora

- Testes automatizados de frontend (Angular): não exigidos pela SPEC, e o tempo foi priorizado
  para cobertura completa de testes de backend (que a SPEC seção 7 exige explicitamente).
- Autenticação/autorização: fora do escopo da SPEC.

---

## 3. Uso de IA

**Nível de uso:** Razoável — usei Claude Code (Anthropic) como assistente de trabalho durante toda a
implementação, com revisão e validação minha em cada etapa em que ele avançasse como: (leitura de diff, testes rodando,
verificação manual no navegador).

### 3.1 Ferramentas

- **Claude Code (Anthropic, modelo Sonnet/Opus da família Claude):** leitura do código base, geração de testes novos, implementação
  do frontend Angular, e execução indireta de comandos (dotnet test, docker compose, docker buildx,
  curl, automação de navegador via extensão Chrome quando foi necessário) para validar cada etapa.

### 3.2 Os 3 prompts que mais influenciaram o resultado

Puxei estes três diretamente do histórico local do Claude Code (não são reconstruídos de
memória). Um ponto importante e honesto sobre o meu processo: fora esses três, a condução da
implementação (quais defeitos investigar, como corrigi-los, os testes a escrever, a estrutura do
frontend) foi conduzida pela IA de forma autônoma a partir do enunciado do desafio — não houve
uma sequência longa de prompts técnicos meus guiando cada decisão. Prefiro declarar isso
explicitamente a fingir um processo mais manual do que foi.

**Prompt 1** — o próprio enunciado do desafio, colado por completo no início da conversa (idêntico
ao `README.md`/`SPEC.md` deste repositório — não duplico os ~22 mil caracteres aqui por já
estarem versionados).

```
# Desafio Técnico 4Tech

A 4Tech constrói sistemas para diversos setores. Trabalhamos com integrações críticas, dados
sensíveis e aplicações que precisam funcionar em produção, não em demo.

Este desafio se parece com o trabalho real do time. Você não vai criar um CRUD do zero, vai
pegar um código que já existe, entender, corrigir e evoluir.

[... conteúdo completo idêntico a README.md e SPEC.md deste repositório ...]
```

- **O que aceitei:** foi a base de tudo — não há o que aceitar/descartar, é o enunciado em si.

**Prompt 2**

```
Atue como um Engenheiro de Software Sênior e Especialista em Qualidade (QA).

Meu objetivo é mapear, compreender e documentar a atual arquitetura e estratégia de testes de um projeto de software existente. Preciso que você analise a base de código e os arquivos de configuração fornecidos e gere uma documentação completa sobre o esquema de testes que o projeto já utiliza hoje.

Por favor, estruture sua análise e documentação cobrindo obrigatoriamente os seguintes pontos:

1. Stack Tecnológica de Testes:

Quais frameworks, bibliotecas e ferramentas de teste estão sendo utilizados (ex: Jest, JUnit, Cypress, PyTest, Selenium, Mocha, etc.)?

Quais bibliotecas auxiliares são usadas para asserções, mocks, stubs e fixtures (ex: Mockito, Sinon, Testing Library)?

2. Pirâmide e Tipos de Testes:

O projeto possui Testes Unitários? Como eles estão organizados?

O projeto possui Testes de Integração? Quais serviços ou bancos de dados eles conectam?

Existem Testes End-to-End (E2E), de Interface (UI) ou de Performance? Onde eles ficam?

3. Padrões de Estrutura e Nomenclatura:

Como os arquivos de teste estão organizados nas pastas (ex: pasta __tests__, espelhamento da pasta src, sufixos .spec.ts ou _test.py)?

Existe algum padrão claro na escrita dos casos de teste (ex: padrão Arrange-Act-Assert / Given-When-Then)?

4. Execução e Automação (CI/CD):

Como os testes são executados localmente (quais scripts do package.json, Makefile ou equivalente)?

Como os testes estão integrados no fluxo de CI/CD (GitHub Actions, GitLab CI, Jenkins)? Existem etapas de bloqueio (gates) caso os testes falhem?

5. Cobertura de Código e Métricas:

O projeto utiliza alguma ferramenta de cobertura de código (Code Coverage) como Istanbul, Jacoco ou SonarQube?

Qual é o formato do relatório gerado e existe alguma métrica mínima exigida configurada?

6. Pontos de Atenção e Oportunidades (Opcional):

Com base na sua análise, aponte rapidamente gargalos visíveis, anti-padrões ou oportunidades de melhoria na arquitetura atual de testes.

Formato de Saída:
Entregue a resposta em formato Markdown, utilizando títulos claros, listas (bullet points) para facilitar a leitura e blocos de código para exemplificar scripts de execução ou padrões de nomenclatura encontrados. O tom deve ser técnico, analítico e voltado para a criação de documentação oficial do sistema.
```

**Prompt 3**

```
Atue como um Engenheiro de Software Sênior e Revisor de Código Especialista em Qualidade (QA).

Meu objetivo agora é auditar a saúde da nossa suíte de testes. Preciso que você analise o código dos testes fornecidos, a árvore de diretórios e os logs de execução (quando fornecidos) para confirmar se os testes passam e se fazem sentido.

Por favor, gere um relatório de auditoria direto e crítico, cobrindo obrigatoriamente os seguintes pontos:

1. Validação de Execução e Confiabilidade:

Confirme se os testes analisados têm a sintaxe e a lógica corretas para passar sem erros.

Aponte possíveis "flaky tests" (testes que podem falhar intermitentemente por dependência de tempo, rede ou estado global).

Identifique falsos positivos (testes que passam, mas cujas asserções não validam o comportamento real da aplicação).

2. Coerência a Nível de Código (Code Review):

Os testes são atômicos e focados em um único comportamento por vez?

As asserções (expects/asserts) são precisas e cobrem caminhos felizes e fluxos de erro (edge cases)?

O uso de mocks, stubs e fixtures está bem implementado, sem causar vazamento de estado (state leakage) entre um teste e outro?

O código dos testes é limpo, legível e de fácil manutenção?

3. Organização de Arquivos e Padrões:

A estrutura de diretórios separa claramente os testes de unidade, integração e E2E?

A nomenclatura dos arquivos e das descrições dos testes (ex: blocos describe e it) é consistente e autoexplicativa?

Os arquivos de configuração de testes (setup) e dados falsos (factories/mocks) estão isolados adequadamente?

4. Plano de Refatoração e Ação:

Liste claramente os arquivos ou blocos de código que precisam de refatoração imediata.

Forneça exemplos práticos em blocos de código mostrando como reescrever os testes problemáticos para que fiquem mais robustos e coerentes.

Formato de Saída:
Entregue a resposta em formato Markdown. Utilize títulos para separar as seções, listas simples para facilitar a leitura e blocos de código para sugerir as melhorias práticas. Mantenha um tom técnico, objetivo e focado na melhoria contínua.
```

### 3.3 O que fiz sem IA

- **A decisão sobre o beneficiário INATIVO congelado e sobre o tamanho de página padrão foram
  minhas, não da IA.** Em ambos os casos a IA só levantou a divergência entre SPEC, teste e
  código e apresentou os caminhos possíveis; coube a mim ler a SPEC 2.3, pesar as duas opções e
  decidir qual seguir — inclusive ajustando o teste existente com a justificativa registrada na
  seção 2.3, em vez de aceitar a primeira sugestão sem questionar.
- **Validei cada etapa manualmente antes de considerá-la pronta**, não só rodando a suíte
  automatizada: subi o `docker compose` local, exercitei os fluxos reais via `curl` (criação,
  conflito de CPF, plano inexistente, exclusão lógica) e testei a aplicação direto no navegador —
  cadastro, edição, reativação de um INATIVO, filtros combinados e o estado de exclusão — para
  confirmar que o comportamento batia com a SPEC na prática, não só nos testes.
- **Revisei linha a linha o código antes de aceitar**, com atenção especial a
  `Beneficiario.AtualizarDados` (a regra do registro congelado) e `ValidadorDeCpf` (cálculo do
  dígito verificador) — os dois trechos com mais lógica de negócio embutida e maior risco de erro
  sutil, detalhados com a explicação completa na seção 4.3.

### 3.4 O que ainda não domino

- O passo de build multi-arquitetura (`docker buildx build --platform linux/amd64,linux/arm64
--push`) e os manifestos de atestação (_attestation manifests_/proveniência) que o BuildKit
  anexa automaticamente às imagens multi-plataforma — rodei o comando e confirmei que as duas
  arquiteturas ficaram publicadas (`docker buildx imagetools inspect`), mas não explicaria em
  detalhe o formato interno desses manifestos de atestação.

---

## 4. Perguntas de compreensão

### 4.1 Concorrência

Duas requisições simultâneas de `POST /beneficiarios` com o mesmo CPF passam pela checagem prévia
em `BeneficiarioServico.GarantirCpfDisponivelAsync` (um `AnyAsync` com `IgnoreQueryFilters`,
porque CPF de um beneficiário excluído logicamente continua ocupado) praticamente ao mesmo tempo —
nenhuma enxerga a outra, porque nenhuma foi persistida no banco no momento da consulta. As duas
seguem para `SalvarAsync` e chamam `SaveChangesAsync`. A garantia real não é essa checagem (ela só
recusa rápido o caso comum): é o índice único `HasIndex(b => b.Cpf).IsUnique()`, definido em
`AppDbContext.OnModelCreating` e aplicado pela migration
`AdicionaExclusaoLogicaEIndiceCpfEmBeneficiarios`. O Postgres aceita o primeiro `INSERT` e rejeita
o segundo com violação de unicidade (SQLSTATE `23505`); o `catch (DbUpdateException) when
(EhViolacaoDeUnicidade(...))` em `SalvarAsync` reconhece esse SQLSTATE e converte em
`ConflitoException` → 409. O teste
`Criacoes_simultaneas_com_mesmo_cpf_devem_criar_apenas_um_beneficiario`
(`tests/Desafio.Api.Tests/BeneficiariosTests.cs`), que dispara duas criações via `Task.WhenAll`,
comprova isso de ponta a ponta: das duas respostas, uma é sempre 201 e a outra sempre 409.

### 4.2 Um defeito que você corrigiu

O `BeneficiariosController.Criar` original tinha um comentário dizendo que "a garantia de
unicidade é o índice único da tabela", mas em `AppDbContext.OnModelCreating` o `Beneficiario` não
tinha índice único nenhum no `Cpf` (só `Plano.Nome` e `Plano.CodigoRegistroAns` tinham). A única
checagem que existia era `_db.Beneficiarios.Any(b => b.Cpf == beneficiario.Cpf)` antes do `Add` —
um check-then-act sem proteção nenhuma por trás. Em produção, sob qualquer volume real de
tráfego, isso quebraria de forma concreta: duas requisições de cadastro com o mesmo CPF chegando
dentro da mesma janela de alguns milissegundos (um duplo clique no botão salvar, um retry
automático de um app com conexão instável, ou até duas pessoas do mesmo RH cadastrando o mesmo
funcionário ao mesmo tempo) resultariam em dois beneficiários com o mesmo CPF na tabela —
violando a SPEC 4.1 e gerando inconsistência real (cobrança duplicada, conflito de plano,
relatório de auditoria errado). Corrigi adicionando `entidade.HasIndex(b => b.Cpf).IsUnique()`
em `AppDbContext` (com a migration correspondente) e o `catch (DbUpdateException)` em
`BeneficiarioServico.SalvarAsync` — a mesma técnica que já existia em `PlanoServico`, só que nunca
tinha sido replicada para `Beneficiario`.

### 4.3 O trecho mais complexo

O método `Beneficiario.AtualizarDados` (`Dominio/Beneficiario.cs`), que aplica a regra de
"registro congelado" da SPEC 2.3. Ele primeiro valida e normaliza os quatro campos recebidos
(nome, data, plano, status) acumulando todos os erros antes de lançar, para reportar tudo de uma
vez. Depois calcula duas condições: `permaneceInativo` (o status **atual** da entidade e o novo
status pedido são os dois `INATIVO`) e `dadosCadastraisMudaram` (compara os valores novos já
validados com os valores atuais da entidade, antes de qualquer atribuição). Só lança o 409 quando
as duas são verdadeiras ao mesmo tempo — ou seja, quando a requisição tenta alterar dado cadastral
**sem** ao mesmo tempo tirar o beneficiário de `INATIVO`. Mudar só o status, em qualquer direção,
nunca cai nessa exceção, porque nesse caso `dadosCadastraisMudaram` é sempre `false`. A parte mais
fácil de errar aqui é comparar contra o status **atual** e não contra o `novoStatus` recém-validado
— se comparasse contra o novo, a regra nunca dispararia, porque o próprio `novoStatus` já seria
`INATIVO` só quando o cliente pede isso, e a checagem de "permanece" perderia o sentido.
