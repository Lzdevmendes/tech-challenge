import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';

import { mensagemDeErro } from '../nucleo/api';
import { Plano } from '../planos/plano';
import { PlanoServico } from '../planos/plano-servico';
import { StatusBeneficiario } from './beneficiario';
import { BeneficiarioServico } from './beneficiario-servico';

function dataNoPassadoValidator(control: AbstractControl): ValidationErrors | null {
  if (!control.value) {
    return null;
  }

  const hoje = new Date().toISOString().slice(0, 10);
  return control.value < hoje ? null : { dataFutura: true };
}

@Component({
  selector: 'app-beneficiario-formulario',
  imports: [ReactiveFormsModule],
  templateUrl: './beneficiario-formulario.html',
  styleUrl: './beneficiario-formulario.css'
})
export class BeneficiarioFormulario implements OnInit {
  private readonly servico = inject(BeneficiarioServico);
  private readonly planoServico = inject(PlanoServico);
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly destroyRef = inject(DestroyRef);

  readonly beneficiarioId = input<string | null>(null);
  readonly salvo = output<void>();
  readonly cancelado = output<void>();

  protected readonly planos = signal<Plano[]>([]);
  protected readonly carregando = signal(false);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly emEdicao = computed(() => this.beneficiarioId() !== null);

  protected readonly form = this.fb.group({
    nomeCompleto: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(120)]],
    cpf: ['', [Validators.required, Validators.pattern(/^[0-9]{11}$/)]],
    dataNascimento: ['', [Validators.required, dataNoPassadoValidator]],
    planoId: ['', [Validators.required]],
    status: ['ATIVO' as StatusBeneficiario]
  });

  ngOnInit(): void {
    this.planoServico
      .listar()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (planos) => this.planos.set(planos) });

    const id = this.beneficiarioId();

    if (id !== null) {
      this.carregarParaEdicao(id);
    }
  }

  private carregarParaEdicao(id: string): void {
    this.carregando.set(true);

    this.servico
      .obter(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (beneficiario) => {
          this.form.setValue({
            nomeCompleto: beneficiario.nome_completo,
            cpf: beneficiario.cpf,
            dataNascimento: beneficiario.data_nascimento,
            planoId: beneficiario.plano_id,
            status: beneficiario.status
          });
          // O CPF não é editável (SPEC 9.4); a API também ignora o campo no PUT.
          this.form.controls.cpf.disable();
          this.carregando.set(false);
        },
        error: (resposta: HttpErrorResponse) => {
          this.erro.set(mensagemDeErro(resposta));
          this.carregando.set(false);
        }
      });
  }

  protected salvar(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.erro.set(null);
    this.salvando.set(true);

    const valores = this.form.getRawValue();
    const id = this.beneficiarioId();

    const operacao = id
      ? this.servico.atualizar(id, {
          nome_completo: valores.nomeCompleto,
          data_nascimento: valores.dataNascimento,
          plano_id: valores.planoId,
          status: valores.status
        })
      : this.servico.criar({
          nome_completo: valores.nomeCompleto,
          cpf: valores.cpf,
          data_nascimento: valores.dataNascimento,
          plano_id: valores.planoId
        });

    operacao.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.salvando.set(false);
        this.salvo.emit();
      },
      error: (resposta: HttpErrorResponse) => {
        this.salvando.set(false);
        this.erro.set(mensagemDeErro(resposta));
      }
    });
  }

  protected cancelar(): void {
    this.cancelado.emit();
  }
}
