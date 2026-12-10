# AWS setup (one time, by hand)

The deploy workflow stays skipped until these steps are done.

## 1. Account safety

1. Create the AWS account. Turn on MFA for the root user, and don't use the root user after that.
2. In IAM Identity Center, create an admin user for yourself.
3. In AWS Budgets, create a **US$1 monthly budget** with an email alert.

## 2. Pick a region

Use `eu-west-1` (Ireland) unless you confirm that `af-south-1` (Cape Town) is covered by the free allowances you need. `af-south-1` is opt-in and its prices are higher.

## 3. Bootstrap CDK

On your machine, with the AWS CLI signed in as your admin user:

```bash
npm ci
npx cdk bootstrap aws://<ACCOUNT_ID>/<REGION>
```

## 4. Let GitHub Actions deploy (OIDC, no stored keys)

1. In IAM, open **Identity providers**, add an OpenID Connect provider with the URL `https://token.actions.githubusercontent.com` and the audience `sts.amazonaws.com`.
2. Create an IAM role named `randcheck-github-deploy` with this trust policy:

```json
{
  "Version": "2012-10-17",
  "Statement": [{
    "Effect": "Allow",
    "Principal": { "Federated": "arn:aws:iam::<ACCOUNT_ID>:oidc-provider/token.actions.githubusercontent.com" },
    "Action": "sts:AssumeRoleWithWebIdentity",
    "Condition": {
      "StringEquals": { "token.actions.githubusercontent.com:aud": "sts.amazonaws.com" },
      "StringLike": { "token.actions.githubusercontent.com:sub": "repo:PapaDon24/RandCheck:*" }
    }
  }]
}
```

3. Give the role permission to assume the CDK bootstrap roles:

```json
{
  "Version": "2012-10-17",
  "Statement": [{
    "Effect": "Allow",
    "Action": "sts:AssumeRole",
    "Resource": "arn:aws:iam::<ACCOUNT_ID>:role/cdk-*"
  }]
}
```

## 5. Configure GitHub

1. Under **Settings → Secrets and variables → Actions → Variables**, add `AWS_ROLE_ARN` (the role's ARN) and `AWS_REGION`.
2. Under **Settings → Environments**, create `dev` and `production`. Add yourself as a required reviewer on `production`.
3. Under **Settings → Branches**, protect `main`: require a pull request, one approval, and the `build-and-test` check.

## Staying at zero cost

- New AWS accounts start on a Free plan that ends after 6 months or when its credits are used up. **Upgrade to the paid plan before then, or AWS suspends the account.** Upgrading doesn't cost anything by itself.
- Lambda, DynamoDB and SQS have always-free monthly allowances. At MVP traffic, RandCheck should stay well inside them.
- After upgrading, move the CloudFront distribution to CloudFront's **Free flat-rate plan** (1M requests and 100 GB a month, plus 5 GB of S3 storage credit). Accounts that are still on the Free Tier can't use it.
