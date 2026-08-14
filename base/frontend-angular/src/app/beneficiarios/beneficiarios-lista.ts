import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { mensagemDeErro } from '../nucleo/api';
import { Plano } from '../planos/plano';
import { PlanoServico } from '../planos/plano-servico';
import { Beneficiario, StatusBeneficiario } from './beneficiario';
import { BeneficiarioServico } from './beneficiario-servico';

const TAMANHO_PAGINA = 10;

@Component({
  selector: 'app-beneficiarios-lista',
  templateUrl: './beneficiarios-lista.html',
  styleUrl: './beneficiarios-lista.css'
})
export class BeneficiariosLista {
  private readonly servico = inject(BeneficiarioServico);
  private readonly planoServico = inject(PlanoServico);
  private readonly destroyRef = inject(DestroyRef);

  readonly editar = output<string>();
  readonly novo = output<void>();

  protected readonly beneficiarios = signal<Beneficiario[]>([]);
  protected readonly planos = signal<Plano[]>([]);
  protected readonly carregando = signal(true);
  protected readonly erro = signal<string | null>(null);
  protected readonly excluindoId = signal<string | null>(null);
  protected readonly confirmandoExclusaoId = signal<string | null>(null);

  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly filtroStatus = signal<StatusBeneficiario | ''>('');
  protected readonly filtroPlanoId = signal('');

  protected readonly totalDePaginas = computed(() => Math.max(1, Math.ceil(this.total() / TAMANHO_PAGINA)));

  // Contador de requisições em andamento: descarta respostas de uma chamada mais antiga que
  // chegue depois de uma mais nova (ex.: dois cliques rápidos em "próxima página").
  private requisicaoAtual = 0;

  constructor() {
    this.planoServico
      .listar()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (planos) => this.planos.set(planos) });

    this.carregar();
  }

  protected nomeDoPlano(planoId: string): string {
    return this.planos().find((plano) => plano.id === planoId)?.nome ?? planoId;
  }

  protected aplicarFiltroStatus(valor: string): void {
    this.filtroStatus.set(valor as StatusBeneficiario | '');
    this.pagina.set(1);
    this.carregar();
  }

  protected aplicarFiltroPlano(valor: string): void {
    this.filtroPlanoId.set(valor);
    this.pagina.set(1);
    this.carregar();
  }

  protected irParaPagina(pagina: number): void {
    if (pagina < 1 || pagina > this.totalDePaginas()) {
      return;
    }

    this.pagina.set(pagina);
    this.carregar();
  }

  protected carregar(): void {
    this.carregando.set(true);
    this.erro.set(null);

    const requisicaoId = ++this.requisicaoAtual;

    // Filtros combináveis: status e plano_id são enviados juntos quando os dois estão
    // preenchidos, refletindo os parâmetros de GET /beneficiarios da SPEC seção 3.
    this.servico
      .listar({
        pagina: this.pagina(),
        tamanho: TAMANHO_PAGINA,
        status: this.filtroStatus() || undefined,
        plano_id: this.filtroPlanoId() || undefined
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (resultado) => {
          if (requisicaoId !== this.requisicaoAtual) {
            return;
          }
          this.beneficiarios.set(resultado.dados);
          this.total.set(resultado.total);
          this.carregando.set(false);
        },
        error: (resposta: HttpErrorResponse) => {
          if (requisicaoId !== this.requisicaoAtual) {
            return;
          }
          this.erro.set(mensagemDeErro(resposta));
          this.carregando.set(false);
        }
      });
  }

  // Confirmação inline em vez de window.confirm(): fica consistente com o resto da tela
  // (que já trata seus próprios estados) e não depende de um dialog nativo do navegador.
  protected pedirConfirmacaoDeExclusao(id: string): void {
    this.confirmandoExclusaoId.set(id);
  }

  protected cancelarExclusao(): void {
    this.confirmandoExclusaoId.set(null);
  }

  protected confirmarExclusao(beneficiario: Beneficiario): void {
    this.confirmandoExclusaoId.set(null);
    this.excluindoId.set(beneficiario.id);
    this.erro.set(null);

    // A linha só some da tela depois da resposta de sucesso do servidor (SPEC 9.5): recarrega
    // a página em vez de remover otimisticamente do array local.
    this.servico
      .excluir(beneficiario.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.excluindoId.set(null);
          this.carregar();
        },
        error: (resposta: HttpErrorResponse) => {
          this.excluindoId.set(null);
          this.erro.set(mensagemDeErro(resposta));
        }
      });
  }
}
