import { cva, type VariantProps } from 'class-variance-authority';

export const cardVariants = /* @__PURE__ */ cva(
  'group/card flex flex-col gap-(--card-spacing) overflow-hidden rounded-xl bg-card py-(--card-spacing) text-sm text-card-foreground ring-1 ring-foreground/10 [--card-spacing:--spacing(4)] has-data-[slot=card-footer]:pb-0 has-[>img:first-child]:pt-0 data-[size=sm]:[--card-spacing:--spacing(3)] data-[size=sm]:has-data-[slot=card-footer]:pb-0 *:[img:first-child]:rounded-t-xl *:[img:last-child]:rounded-b-xl',
  {
    variants: {
      zSize: {
        default: '',
        sm: '',
      },
    },
  },
);

export type ZardCardSizeType = NonNullable<VariantProps<typeof cardVariants>['zSize']>;

export const cardHeaderVariants = /* @__PURE__ */ cva(
  'group/card-header @container/card-header grid auto-rows-min items-start gap-1 rounded-t-xl px-(--card-spacing) has-data-[slot=card-action]:grid-cols-[1fr_auto] has-data-[slot=card-description]:grid-rows-[auto_auto] [&.border-b]:pb-(--card-spacing)',
);

export const cardTitleVariants = /* @__PURE__ */ cva('text-base/snug font-medium group-data-[size=sm]/card:text-sm');

export const cardDescriptionVariants = /* @__PURE__ */ cva('text-sm text-muted-foreground');

export const cardActionVariants = /* @__PURE__ */ cva('col-start-2 row-span-2 row-start-1 self-start justify-self-end');

export const cardContentVariants = /* @__PURE__ */ cva('px-(--card-spacing)');

export const cardFooterVariants = /* @__PURE__ */ cva('flex items-center rounded-b-xl bg-muted/50 p-(--card-spacing)');
