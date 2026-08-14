import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { API_BASE } from '../nucleo/api';
import {
  Beneficiario,
  BeneficiarioAtualizacao,
  BeneficiarioCriacao,
  BeneficiariosPaginados,
  FiltrosDeBeneficiarios
} from './beneficiario';

/**
 * Todo acesso à API passa por um serviço. Componente não chama HttpClient direto.
 */
@Injectable({ providedIn: 'root' })
export class BeneficiarioServico {
  private readonly http = inject(HttpClient);
  private readonly base = inject(API_BASE);

  listar(filtros: FiltrosDeBeneficiarios): Observable<BeneficiariosPaginados> {
    let params = new HttpParams();

    if (filtros.pagina) {
      params = params.set('pagina', filtros.pagina);
    }
    if (filtros.tamanho) {
      params = params.set('tamanho', filtros.tamanho);
    }
    if (filtros.status) {
      params = params.set('status', filtros.status);
    }
    if (filtros.plano_id) {
      params = params.set('plano_id', filtros.plano_id);
    }

    return this.http.get<BeneficiariosPaginados>(`${this.base}/beneficiarios`, { params });
  }

  obter(id: string): Observable<Beneficiario> {
    return this.http.get<Beneficiario>(`${this.base}/beneficiarios/${id}`);
  }

  criar(dados: BeneficiarioCriacao): Observable<Beneficiario> {
    return this.http.post<Beneficiario>(`${this.base}/beneficiarios`, dados);
  }

  atualizar(id: string, dados: BeneficiarioAtualizacao): Observable<Beneficiario> {
    return this.http.put<Beneficiario>(`${this.base}/beneficiarios/${id}`, dados);
  }

  excluir(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/beneficiarios/${id}`);
  }
}
