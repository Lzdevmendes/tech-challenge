import { Component, signal } from '@angular/core';

import { BeneficiarioFormulario } from './beneficiario-formulario';
import { BeneficiariosLista } from './beneficiarios-lista';

/**
 * O projeto não usa roteamento (é uma SPA de página única). Este componente é o único ponto
 * que decide entre mostrar a listagem ou o formulário, evitando trazer o Angular Router para
 * duas telas — consistente com o escopo pequeno de propósito da SPEC seção 9.
 */
@Component({
  selector: 'app-beneficiarios-pagina',
  imports: [BeneficiariosLista, BeneficiarioFormulario],
  templateUrl: './beneficiarios-pagina.html',
  styleUrl: './beneficiarios-pagina.css'
})
export class BeneficiariosPagina {
  protected readonly modoFormulario = signal(false);
  protected readonly idEmEdicao = signal<string | null>(null);

  protected novo(): void {
    this.idEmEdicao.set(null);
    this.modoFormulario.set(true);
  }

  protected editar(id: string): void {
    this.idEmEdicao.set(id);
    this.modoFormulario.set(true);
  }

  protected voltarParaLista(): void {
    this.modoFormulario.set(false);
  }
}
