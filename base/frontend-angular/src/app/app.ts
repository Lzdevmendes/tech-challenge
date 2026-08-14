import { Component } from '@angular/core';

import { BeneficiariosPagina } from './beneficiarios/beneficiarios-pagina';
import { PlanosLista } from './planos/planos-lista';

@Component({
  selector: 'app-root',
  imports: [PlanosLista, BeneficiariosPagina],
  templateUrl: './app.html',
  styleUrl: './app.css'
})
export class App {}
